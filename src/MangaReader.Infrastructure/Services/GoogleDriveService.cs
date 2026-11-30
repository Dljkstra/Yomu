using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;

namespace MangaReader.Infrastructure.Services;

/// <summary>
/// Prototipo de importador desde carpetas públicas de Google Drive.
/// Usa únicamente endpoints públicos (sin OAuth ni API key):
///   - Listado: https://drive.google.com/embeddedfolderview?id={FOLDER_ID}
///   - Descarga: https://drive.usercontent.google.com/download?id={FILE_ID}&export=download
///   - Miniatura (solo imágenes/docs renderables): https://drive.google.com/thumbnail?id={FILE_ID}
/// El parser HTML está deliberadamente aislado: si Google cambia el marcado, solo hay
/// que tocar GetEntriesRegex / el bucle de ParseFolderHtml.
/// </summary>
public sealed class GoogleDriveService : IGoogleDriveService
{
    // CookieContainer: necesario para el flujo de confirmación de archivos grandes.
    private static readonly CookieContainer Cookies = new();

    private static readonly HttpClient Http = new(new HttpClientHandler
    {
        AllowAutoRedirect = true,
        UseCookies = true,
        CookieContainer = Cookies,
        // El User-Agent se fija por request (no en DefaultRequestHeaders) para
        // no interferir con el handler; algunos handlers lo ignoran si va global.
    })
    {
        Timeout = TimeSpan.FromMinutes(10)
    };

    private const string BrowserUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36";

    private static readonly HashSet<string> DocumentExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".epub", ".pdf", ".cbz", ".cbr", ".cb7"
    };

    // Un entry va desde su 'id="entry-{ID}"' hasta el siguiente (o el final del bloque).
    private static readonly Regex EntrySplit = new(
        "<div class=\"flip-entry\" id=\"entry-(?<id>[A-Za-z0-9_-]+)\"",
        RegexOptions.Compiled);

    private static readonly Regex MimeRegex = new(
        "/type/(?<mime>[^\"]+)\"",
        RegexOptions.Compiled);

    private static readonly Regex TitleRegex = new(
        "<div class=\"flip-entry-title\">(?<title>.*?)</div>",
        RegexOptions.Singleline);

    private static readonly Regex LastModifiedRegex = new(
        "<div class=\"flip-entry-last-modified\"><div>(?<date>.*?)</div>",
        RegexOptions.Singleline);

    public bool TryExtractFolderId(string urlOrId, out string folderId)
    {
        folderId = string.Empty;
        if (string.IsNullOrWhiteSpace(urlOrId)) return false;

        var input = urlOrId.Trim();

        // Un enlace /file/d/{id} apunta a un archivo individual, no a una carpeta.
        if (input.Contains("/file/d/", StringComparison.OrdinalIgnoreCase))
            return false;

        // ID en crudo (25+ caracteres alfanuméricos con - y _)
        if (Regex.IsMatch(input, "^[A-Za-z0-9_-]{20,}$"))
        {
            folderId = input;
            return true;
        }

        // /folders/{id}  |  ?id={id}  |  embeddedfolderview?id={id}
        var m = Regex.Match(input, @"(?:folders/|[?&]id=)([A-Za-z0-9_-]{20,})");
        if (m.Success)
        {
            folderId = m.Groups[1].Value;
            return true;
        }

        return false;
    }

    public bool TryExtractFileId(string url, out string fileId)
    {
        fileId = string.Empty;
        if (string.IsNullOrWhiteSpace(url)) return false;

        var m = Regex.Match(url.Trim(), @"/file/d/([A-Za-z0-9_-]{20,})");
        if (m.Success)
        {
            fileId = m.Groups[1].Value;
            return true;
        }

        return false;
    }

    public async Task<List<DriveNode>> ListFolderAsync(string folderId, CancellationToken cancellationToken = default)
    {
        var url = $"https://drive.google.com/embeddedfolderview?id={Uri.EscapeDataString(folderId)}";
        string html = await GetStringAsync(url, cancellationToken);
        return ParseFolderHtml(html);
    }

    public async Task<DriveNode?> GetSingleFileAsync(string fileId, CancellationToken cancellationToken = default)
    {
        var url = $"https://drive.google.com/file/d/{Uri.EscapeDataString(fileId)}/view";
        string html = await GetStringAsync(url, cancellationToken);
        return ParseSingleFileHtml(fileId, html);
    }

    public static DriveNode ParseSingleFileHtml(string fileId, string html)
    {
        string rawTitle = string.Empty;
        var titleMatch = Regex.Match(html ?? string.Empty, @"<title>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (titleMatch.Success)
        {
            rawTitle = WebUtility.HtmlDecode(titleMatch.Groups[1].Value).Trim();
        }

        const string driveSuffix = " - Google Drive";
        if (rawTitle.EndsWith(driveSuffix, StringComparison.OrdinalIgnoreCase))
        {
            rawTitle = rawTitle.Substring(0, rawTitle.Length - driveSuffix.Length).Trim();
        }

        if (string.IsNullOrWhiteSpace(rawTitle) ||
            rawTitle.Equals("Google Drive", StringComparison.OrdinalIgnoreCase))
        {
            rawTitle = fileId;
        }

        string ext = Path.GetExtension(rawTitle).ToLowerInvariant();
        bool isImage = ext.Length > 0 && ImageExtensions.Contains(ext);
        bool supported = !isImage && (ext.Length == 0 || DocumentExtensions.Contains(ext));

        return new DriveNode
        {
            Id = fileId,
            Name = rawTitle,
            Kind = DriveNodeKind.File,
            Extension = ext,
            IsSupportedDocument = supported
        };
    }

    private static List<DriveNode> ParseFolderHtml(string html)
    {
        var nodes = new List<DriveNode>();
        var matches = EntrySplit.Matches(html);

        for (int i = 0; i < matches.Count; i++)
        {
            var m = matches[i];
            int start = m.Index;
            int end = (i + 1 < matches.Count) ? matches[i + 1].Index : html.Length;
            string block = html.Substring(start, end - start);

            string id = m.Groups["id"].Value;

            var kind = block.Contains("drive.google.com/file/d/", StringComparison.Ordinal)
                ? DriveNodeKind.File
                : block.Contains("drive.google.com/drive/folders/", StringComparison.Ordinal)
                    ? DriveNodeKind.Folder
                    : DriveNodeKind.File; // sin marcador explícito: asumir archivo

            string mime = string.Empty;
            var mimeMatch = MimeRegex.Match(block);
            if (mimeMatch.Success)
            {
                mime = Uri.UnescapeDataString(mimeMatch.Groups["mime"].Value);
            }

            string title = FirstGroup(TitleRegex, block, "title");
            title = WebUtility.HtmlDecode(title).Trim();
            if (string.IsNullOrEmpty(title)) title = id;

            string? lastModified = FirstGroup(LastModifiedRegex, block, "date");
            lastModified = string.IsNullOrEmpty(lastModified) ? null : WebUtility.HtmlDecode(lastModified).Trim();

            string ext = string.Empty;
            if (kind == DriveNodeKind.File)
            {
                ext = MapExtension(mime) ?? string.Empty;
                // MIME genérico (p. ej. application/octet-stream): si el título trae una
                // extensión reconocida, úsala para poder nombrar la descarga y detectar el formato.
                if (string.IsNullOrEmpty(ext))
                {
                    string fromName = Path.GetExtension(title);
                    if (!string.IsNullOrEmpty(fromName) &&
                        (DocumentExtensions.Contains(fromName) || ImageExtensions.Contains(fromName)))
                    {
                        ext = fromName.ToLowerInvariant();
                    }
                }
            }
            bool supported = kind == DriveNodeKind.File && ext.Length > 0 && DocumentExtensions.Contains(ext);

            nodes.Add(new DriveNode
            {
                Id = id,
                Name = title,
                Kind = kind,
                MimeType = mime,
                Extension = ext,
                LastModified = lastModified,
                IsSupportedDocument = supported
            });
        }

        return nodes;
    }

    private static string FirstGroup(Regex regex, string input, string group)
    {
        var m = regex.Match(input);
        return m.Success ? m.Groups[group].Value : string.Empty;
    }

    /// <summary>MIME del visor de Drive → extensión local reconocida por FileDetectionService.</summary>
    public static string? MapExtension(string mime)
    {
        if (string.IsNullOrEmpty(mime)) return null;
        var m = mime.ToLowerInvariant();

        if (m.Contains("epub")) return ".epub";
        if (m.Contains("pdf")) return ".pdf";
        if (m.Contains("comicbook+zip") || m == "application/zip" || m.Contains("zip")) return ".cbz";
        if (m.Contains("rar")) return ".cbr";
        if (m.Contains("7z")) return ".cb7";

        // Imágenes: se reconocen pero NO son importables de forma individual (no son un tomo).
        if (m == "image/jpeg" || m == "image/jpg") return ".jpg";
        if (m == "image/png") return ".png";
        if (m == "image/webp") return ".webp";
        if (m == "image/gif") return ".gif";
        if (m == "image/bmp") return ".bmp";

        return null;
    }

    public string? GetThumbnailUrl(string fileId, int width = 400)
    {
        if (string.IsNullOrEmpty(fileId)) return null;
        return $"https://drive.google.com/thumbnail?id={Uri.EscapeDataString(fileId)}&sz=w{width}";
    }

    public async Task<string> DownloadFileAsync(
        DriveNode file,
        string destinationFolder,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(destinationFolder);

        string baseName = string.IsNullOrWhiteSpace(file.Name) ? file.Id : SanitizeFileName(file.Name);
        string ext = string.IsNullOrEmpty(file.Extension) ? string.Empty : file.Extension;

        // Se prueban varios hosts/endpoints. drive.google.com va primero porque es el mismo
        // host del listado (SSL verificado) y sirve archivos pequeños directamente; usercontent
        // es el que usa el navegador para grandes, pero en algunas redes su cadena de
        // certificados falla (SSL). Cada intento se aísla: un fallo no aborta los demás.
        var candidateUrls = new List<string>
        {
            $"https://drive.google.com/uc?id={file.Id}&export=download&confirm=t",
            $"https://drive.google.com/uc?id={file.Id}&export=download",
            $"https://drive.usercontent.google.com/download?id={file.Id}&export=download&confirm=t"
        };

        var failures = new List<string>();

        foreach (var url in candidateUrls)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.TryAddWithoutValidation("User-Agent", BrowserUserAgent);

                using var response = await Http.SendAsync(
                    request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    failures.Add($"{(int)response.StatusCode} {response.ReasonPhrase} @ {HostOf(url)}");
                    continue;
                }

                string contentType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;

                // Página HTML de aviso ("Google Drive - Scan error" / consentimiento): extraer
                // el action real + tokens y reintentar una vez.
                if (contentType.StartsWith("text/html", StringComparison.OrdinalIgnoreCase))
                {
                    string body = await response.Content.ReadAsStringAsync(cancellationToken);
                    string? resolved = TryBuildConfirmUrl(body, file.Id);
                    if (resolved != null)
                    {
                        using var retry = new HttpRequestMessage(HttpMethod.Get, resolved);
                        retry.Headers.TryAddWithoutValidation("User-Agent", BrowserUserAgent);
                        using var retryResp = await Http.SendAsync(
                            retry, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

                        if (retryResp.IsSuccessStatusCode &&
                            !((retryResp.Content.Headers.ContentType?.MediaType ?? string.Empty)
                                .StartsWith("text/html", StringComparison.OrdinalIgnoreCase)))
                        {
                            string fileName = ResolveFileName(retryResp, baseName, ext);
                            return await SaveStreamAsync(retryResp, destinationFolder, fileName, progress, cancellationToken);
                        }
                    }
                    failures.Add($"Intersticial sin resolver @ {HostOf(url)}");
                    continue; // probar siguiente candidato
                }

                string name = ResolveFileName(response, baseName, ext);
                return await SaveStreamAsync(response, destinationFolder, name, progress, cancellationToken);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                // SSL, DNS, red...: registrar (incluida la causa interna) y seguir con el siguiente host.
                var inner = ex.InnerException?.Message;
                failures.Add($"{ex.GetType().Name} @ {HostOf(url)}" + (inner != null ? $" ({inner})" : string.Empty));
            }
        }

        throw new InvalidOperationException(
            "No se pudo descargar el archivo. " +
            (failures.Count > 0 ? "Detalles: " + string.Join(" | ", failures) : "La carpeta podría no ser pública."));
    }

    private static string HostOf(string url)
    {
        try { return new Uri(url).Host; }
        catch { return url; }
    }

    private static string ResolveFileName(HttpResponseMessage response, string baseName, string ext)
    {
        // Content-Disposition suele traer el nombre real almacenado (a veces con extensión).
        var cd = response.Content.Headers.ContentDisposition;
        string? fromHeader = !string.IsNullOrWhiteSpace(cd?.FileName)
            ? cd!.FileName!.Trim('"')
            : (!string.IsNullOrWhiteSpace(cd?.FileNameStar) ? cd!.FileNameStar : null);

        if (!string.IsNullOrEmpty(fromHeader))
        {
            fromHeader = SanitizeFileName(Path.GetFileName(fromHeader));
            // Si el nombre ya trae una extensión reconocida, respetarla.
            var headerExt = Path.GetExtension(fromHeader);
            if (!string.IsNullOrEmpty(headerExt) &&
                (DocumentExtensions.Contains(headerExt) || ImageExtensions.Contains(headerExt)))
            {
                return fromHeader;
            }
            return fromHeader + (string.IsNullOrEmpty(ext) ? string.Empty : ext);
        }

        return baseName + (string.IsNullOrEmpty(ext) ? ".bin" : ext);
    }

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp"
    };

    private static async Task<string> SaveStreamAsync(
        HttpResponseMessage response,
        string destinationFolder,
        string fileName,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        string target = Path.Combine(destinationFolder, fileName);
        // Evitar sobrescribir/colisiones: numerar si ya existe.
        target = GetUniquePath(target);

        long? total = response.Content.Headers.ContentLength;
        await using var src = await response.Content.ReadAsStreamAsync(ct);
        await using var dst = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);

        var buffer = new byte[81920];
        long done = 0;
        int read;
        long lastReport = 0;
        while ((read = await src.ReadAsync(buffer, ct)) > 0)
        {
            await dst.WriteAsync(buffer.AsMemory(0, read), ct);
            done += read;
            if (total is > 0 && done - lastReport >= 262_144) // ~256 KB
            {
                progress?.Report(Math.Min(1.0, (double)done / total.Value));
                lastReport = done;
            }
        }

        progress?.Report(1.0);
        return target;
    }

    private static string GetUniquePath(string path)
    {
        if (!File.Exists(path)) return path;
        string dir = Path.GetDirectoryName(path) ?? string.Empty;
        string name = Path.GetFileNameWithoutExtension(path);
        string ext = Path.GetExtension(path);
        int i = 1;
        string candidate;
        do
        {
            candidate = Path.Combine(dir, $"{name} ({i++}){ext}");
        } while (File.Exists(candidate));
        return candidate;
    }

    /// <summary>
    /// Extrae del HTML de aviso el action del formulario y sus inputs ocultos (uuid, confirm)
    /// para reconstruir una URL de descarga directa.
    /// </summary>
    private static string? TryBuildConfirmUrl(string html, string fileId)
    {
        var action = Regex.Match(html, "<form[^>]*action=\"(?<a>[^\"]+)\"", RegexOptions.IgnoreCase);
        string baseUrl = action.Success ? UnescapeHtml(action.Groups["a"].Value)
                                         : "https://drive.usercontent.google.com/download";

        string uuid = ExtractHiddenInput(html, "uuid");
        string confirm = ExtractHiddenInput(html, "confirm");
        if (string.IsNullOrEmpty(confirm)) confirm = "t";

        var sb = new StringBuilder(baseUrl);
        sb.Append(baseUrl.Contains('?') ? '&' : '?');
        sb.Append("id=").Append(Uri.EscapeDataString(fileId));
        sb.Append("&export=download");
        sb.Append("&confirm=").Append(Uri.EscapeDataString(confirm));
        if (!string.IsNullOrEmpty(uuid))
            sb.Append("&uuid=").Append(Uri.EscapeDataString(uuid));
        return sb.ToString();
    }

    private static string ExtractHiddenInput(string html, string name)
    {
        var m = Regex.Match(
            html,
            $"type=\"hidden\"[^>]*name=\"{Regex.Escape(name)}\"[^>]*value=\"(?<v>[^\"]*)\"",
            RegexOptions.IgnoreCase);
        if (!m.Success)
        {
            m = Regex.Match(
                html,
                $"name=\"{Regex.Escape(name)}\"[^>]*value=\"(?<v>[^\"]*)\"",
                RegexOptions.IgnoreCase);
        }
        return m.Success ? UnescapeHtml(m.Groups["v"].Value) : string.Empty;
    }

    private static string UnescapeHtml(string s) => WebUtility.HtmlDecode(s);

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (char c in name)
        {
            sb.Append(invalid.Contains(c) || c == '/' || c == '\\' ? '_' : c);
        }
        string clean = sb.ToString().Trim().TrimEnd('.');
        if (clean.Length > 120) clean = clean[..120];
        return string.IsNullOrEmpty(clean) ? "archivo" : clean;
    }

    private static async Task<string> GetStringAsync(string url, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", BrowserUserAgent);
        request.Headers.Accept.ParseAdd("text/html,application/xhtml+xml,*/*;q=0.8");

        using var response = await Http.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidOperationException("La carpeta no es pública o el enlace es inválido (404).");
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct);
    }
}
