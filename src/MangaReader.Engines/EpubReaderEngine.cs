using System.Text;
using System.Text.RegularExpressions;
using MangaReader.Domain.Common;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using VersOne.Epub;

namespace MangaReader.Engines;

public class EpubReaderEngine : IEpubReaderEngine
{
    private EpubBook? _book;
    private readonly List<EpubTocItem> _tableOfContents = new();
    private readonly List<EpubSpineItem> _spine = new();

    // Índices de imágenes para resolución O(1) durante la inyección de data-uris
    private Dictionary<string, EpubLocalByteContentFile> _imageByPath = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, EpubLocalByteContentFile> _imageByName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _dataUriCache = new(StringComparer.OrdinalIgnoreCase);

    // Patrones de sanitización/resolución precompilados (se usan por cada renderizado de capítulo)
    private static readonly Regex ScriptTagRegex = new(@"<script[\s\S]*?</script>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex IframeTagRegex = new(@"<iframe[\s\S]*?</iframe>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex UnsafeEmbedTagRegex = new(@"<(?:object|embed|applet|form)[\s\S]*?</(?:object|embed|applet|form)>|<(?:meta|base|object|embed)\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex InlineEventRegex = new(@"\son\w+\s*=\s*(['""]).*?\1", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex UnsafeUriAttrRegex = new(@"((?:href|src|xlink:href)\s*=\s*[""'])\s*(?:javascript|vbscript|data:text/html)\s*:[^""']*([""'])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex BodyTagRegex = new(@"<body[^>]*>([\s\S]*?)</body>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ImgTagRegex = new(@"(<img[^>]+?src=[""'])([^""']+)([""'][^>]*>)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    // Portadas SVG: <image ... xlink:href="..." /> o <image ... href="..." />
    private static readonly Regex SvgImageTagRegex = new(@"(<image[^>]+?(?:xlink:href|href)=[""'])([^""']+)([""'][^>]*>)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public string Title => _book?.Title ?? string.Empty;
    public string Author => _book?.Author ?? string.Empty;
    public string? Description => _book?.Description;
    public IReadOnlyList<EpubTocItem> TableOfContents => _tableOfContents;
    public IReadOnlyList<EpubSpineItem> Spine => _spine;

    public async Task<bool> LoadAsync(string filePath, CancellationToken cancellationToken = default)
    {
        Close();

        if (!File.Exists(filePath)) return false;

        try
        {
            _book = await EpubReader.ReadBookAsync(filePath);
            if (_book == null) return false;

            // 0. Indexar imágenes locales para resolución rápida por ruta/nombre
            if (_book.Content?.Images?.Local != null)
            {
                var byPath = new Dictionary<string, EpubLocalByteContentFile>(StringComparer.OrdinalIgnoreCase);
                var byName = new Dictionary<string, EpubLocalByteContentFile>(StringComparer.OrdinalIgnoreCase);
                foreach (var img in _book.Content.Images.Local)
                {
                    if (!string.IsNullOrEmpty(img.FilePath)) byPath[img.FilePath] = img;
                    if (!string.IsNullOrEmpty(img.Key)) byPath[img.Key] = img;
                    var name = Path.GetFileName(img.FilePath);
                    if (!string.IsNullOrEmpty(name)) byName[name] = img;
                }
                _imageByPath = byPath;
                _imageByName = byName;
            }

            // 1. Construir Tabla de Contenidos
            if (_book.Navigation != null)
            {
                foreach (var navItem in _book.Navigation)
                {
                    _tableOfContents.Add(MapNavigationItem(navItem));
                }
            }

            // 2. Mapa ruta-de-contenido -> titulo legible a partir del TOC (incluye subniveles),
            //    para que los capitulos del spine muestren el nombre real y no el archivo .html.
            var titleByPath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var titleByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var toc in _tableOfContents)
                EpubChapterTitleResolver.Collect(toc, titleByPath, titleByName);

            // 3. Construir Spine (ReadingOrder)
            if (_book.ReadingOrder != null)
            {
                for (int i = 0; i < _book.ReadingOrder.Count; i++)
                {
                    var item = _book.ReadingOrder[i];
                    _spine.Add(new EpubSpineItem
                    {
                        Id = item.Key ?? $"chapter_{i}",
                        Title = EpubChapterTitleResolver.Resolve(item.FilePath, item.Key, titleByPath, titleByName, i),
                        FilePath = item.FilePath
                    });
                }
            }

            return true;
        }
        catch
        {
            Close();
            return false;
        }
    }

    private static EpubTocItem MapNavigationItem(EpubNavigationItem item)
    {
        var toc = new EpubTocItem
        {
            Title = item.Title ?? "Sin título",
            ContentFileName = item.Link?.ContentFilePath ?? string.Empty,
            Anchor = item.Link?.Anchor
        };

        if (item.NestedItems != null)
        {
            foreach (var child in item.NestedItems)
            {
                toc.Children.Add(MapNavigationItem(child));
            }
        }

        return toc;
    }

    public Task<string> RenderChapterHtmlAsync(
        string spineItemIdOrHref,
        EpubTheme theme,
        double fontSize,
        string fontFamily,
        double lineHeight,
        double marginWidth,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() => RenderChapterHtmlCore(
            spineItemIdOrHref, theme, fontSize, fontFamily, lineHeight, marginWidth, cancellationToken), cancellationToken);
    }

    private string RenderChapterHtmlCore(
        string spineItemIdOrHref,
        EpubTheme theme,
        double fontSize,
        string fontFamily,
        double lineHeight,
        double marginWidth,
        CancellationToken cancellationToken)
    {
        if (_book == null) return "<html><body><p>No hay libro cargado.</p></body></html>";
        cancellationToken.ThrowIfCancellationRequested();

        EpubLocalTextContentFile? chapter = null;

        // Buscar por ID o por FilePath en ReadingOrder
        if (_book.ReadingOrder != null)
        {
            chapter = _book.ReadingOrder.FirstOrDefault(c =>
                c.Key == spineItemIdOrHref ||
                c.FilePath.Equals(spineItemIdOrHref, StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileName(c.FilePath).Equals(Path.GetFileName(spineItemIdOrHref), StringComparison.OrdinalIgnoreCase));

            chapter ??= _book.ReadingOrder.FirstOrDefault();
        }

        if (chapter == null)
        {
            return "<html><body><p>Capítulo no encontrado.</p></body></html>";
        }

        string rawHtml = chapter.Content;

        // Seguridad: Sanitizar scripts, objetos embebidos, atributos inline y URIs peligrosas
        rawHtml = ScriptTagRegex.Replace(rawHtml, string.Empty);
        rawHtml = IframeTagRegex.Replace(rawHtml, string.Empty);
        rawHtml = UnsafeEmbedTagRegex.Replace(rawHtml, string.Empty);
        rawHtml = InlineEventRegex.Replace(rawHtml, string.Empty);
        rawHtml = UnsafeUriAttrRegex.Replace(rawHtml, "$1#$2");

        // Resolver imágenes locales embebidas como data-uris
        rawHtml = EmbedLocalImages(rawHtml, chapter.FilePath);
        cancellationToken.ThrowIfCancellationRequested();

        // Colores según tema
        string bgColor = theme switch
        {
            EpubTheme.Dark => "#181818",
            EpubTheme.Sepia => "#fbf0d9",
            _ => "#ffffff"
        };

        string textColor = theme switch
        {
            EpubTheme.Dark => "#e2e2e2",
            EpubTheme.Sepia => "#5f4b32",
            _ => "#1a1a1a"
        };

        string linkColor = theme switch
        {
            EpubTheme.Dark => "#4ea8de",
            EpubTheme.Sepia => "#8b5e34",
            _ => "#0066cc"
        };

        // Generar HTML estilizado con diseño limpio
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html><head><meta charset=\"utf-8\" />");
        sb.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0\" />");
        sb.AppendLine("<style>");
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        sb.AppendLine($@"
            body {{
                background-color: {bgColor};
                color: {textColor};
                font-family: '{fontFamily}', -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif;
                font-size: {fontSize.ToString(inv)}px;
                line-height: {lineHeight.ToString(inv)};
                padding: 24px {marginWidth.ToString(inv)}px 80px {marginWidth.ToString(inv)}px;
                max-width: 900px;
                margin: 0 auto;
                word-wrap: break-word;
                text-rendering: optimizeLegibility;
                -webkit-font-smoothing: antialiased;
            }}
            img {{
                max-width: 100%;
                height: auto;
                display: block;
                margin: 16px auto;
                border-radius: 4px;
            }}
            a {{
                color: {linkColor};
                text-decoration: underline;
            }}
            p {{
                margin-bottom: 1.2em;
                text-align: justify;
                hyphens: auto;
            }}
            h1, h2, h3, h4, h5, h6 {{
                color: {textColor};
                font-weight: 600;
                margin-top: 1.5em;
                margin-bottom: 0.6em;
            }}
            blockquote {{
                border-left: 3px solid rgba(128,128,128,0.4);
                padding-left: 16px;
                margin-left: 0;
                font-style: italic;
            }}
            pre, code {{
                font-family: Consolas, monospace;
                background-color: rgba(128,128,128,0.15);
                padding: 2px 4px;
                border-radius: 3px;
            }}
        ");
        sb.AppendLine("</style></head>");
        sb.AppendLine("<body>");

        // Extraer solo el contenido dentro de <body> si ya tiene estructura HTML completa
        var bodyMatch = BodyTagRegex.Match(rawHtml);
        if (bodyMatch.Success)
        {
            sb.AppendLine(bodyMatch.Groups[1].Value);
        }
        else
        {
            sb.AppendLine(rawHtml);
        }

        sb.AppendLine("</body></html>");
        return sb.ToString();
    }

    private string EmbedLocalImages(string html, string currentChapterPath)
    {
        if (_book?.Content?.Images == null || _imageByPath.Count == 0) return html;

        // <img src="..."> y <image xlink:href="..."> (portadas SVG) se resuelven igual
        html = ImgTagRegex.Replace(html, match => EmbedImageMatch(match, currentChapterPath));
        html = SvgImageTagRegex.Replace(html, match => EmbedImageMatch(match, currentChapterPath));
        return html;
    }

    private string EmbedImageMatch(Match match, string currentChapterPath)
    {
        string prefix = match.Groups[1].Value;
        string src = match.Groups[2].Value;
        string suffix = match.Groups[3].Value;

        if (src.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
            src.StartsWith("http:", StringComparison.OrdinalIgnoreCase) ||
            src.StartsWith("https:", StringComparison.OrdinalIgnoreCase))
        {
            return match.Value;
        }

        // Normalizar ruta relativa dentro del epub y resolver en O(1)
        string resolvedPath = ResolveRelativePath(currentChapterPath, src);

        EpubLocalByteContentFile? imageFile = null;
        if (_imageByPath.TryGetValue(resolvedPath, out var byPath) ||
            _imageByPath.TryGetValue(src, out byPath))
        {
            imageFile = byPath;
        }
        else if (_imageByName.TryGetValue(Path.GetFileName(src), out var byName))
        {
            imageFile = byName;
        }

        if (imageFile?.Content != null)
        {
            // Cachear el data-URI: cambia de tamaño/tema el texto, pero la imagen no se re-codifica
            string dataUri = GetOrBuildDataUri(imageFile);
            return $"{prefix}{dataUri}{suffix}";
        }

        return match.Value;
    }

    private string GetOrBuildDataUri(EpubLocalByteContentFile imageFile)
    {
        if (_dataUriCache.TryGetValue(imageFile.FilePath, out var cached))
        {
            return cached;
        }

        string ext = Path.GetExtension(imageFile.FilePath).ToLowerInvariant();
        string mime = ext switch
        {
            ".png" => "image/png",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".svg" => "image/svg+xml",
            _ => "image/jpeg"
        };

        string dataUri = $"data:{mime};base64,{Convert.ToBase64String(imageFile.Content)}";
        _dataUriCache[imageFile.FilePath] = dataUri;
        return dataUri;
    }

    private static string ResolveRelativePath(string basePath, string relativePath)
    {
        try
        {
            string? baseDir = Path.GetDirectoryName(basePath);
            if (string.IsNullOrEmpty(baseDir)) return relativePath;

            string combined = Path.Combine(baseDir, relativePath);
            return Path.GetFullPath(combined).Replace('\\', '/');
        }
        catch
        {
            return relativePath;
        }
    }

    public Task<byte[]?> GetResourceBytesAsync(string resourcePath)
    {
        if (_book?.Content == null) return Task.FromResult<byte[]?>(null);

        if (_imageByPath.TryGetValue(resourcePath, out var image))
        {
            return Task.FromResult<byte[]?>(image.Content);
        }

        return Task.FromResult<byte[]?>(null);
    }

    public void Close()
    {
        _book = null;
        _tableOfContents.Clear();
        _spine.Clear();
        _imageByPath = new(StringComparer.OrdinalIgnoreCase);
        _imageByName = new(StringComparer.OrdinalIgnoreCase);
        _dataUriCache.Clear();
    }

    public void Dispose()
    {
        Close();
    }
}
