using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MangaReader.Domain.Interfaces;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;
using UglyToad.PdfPig.Exceptions;
using UglyToad.PdfPig.Outline;
using VersOne.Epub;

namespace MangaReader.Infrastructure.Services;

/// <summary>
/// Conversor 100% offline de libros PDF a EPUB 3 fluido.
/// Abre el PDF original estrictamente en modo solo lectura, conserva estilos (cursiva/negrita),
/// citas, listas, notas al pie, imágenes embebidas, índice navegable, lectura en 2 columnas,
/// filtrado de folios/encabezados y auto-validación estricta con VersOne.Epub.
/// </summary>
public sealed class PdfToEpubConverterService : IPdfToEpubConverter
{
    private readonly IPdfRendererService? _pdfRenderer;
    private readonly IPageTextExtractor? _ocrExtractor;

    private static readonly Regex PureFolioRegex = new(
        @"^\s*[-–—·|\[\]()]?\s*(?:p[áa]g\.?|p[áa]gina|page)?\s*(?:\d{1,5}|[ivxlcdm]{1,7})\s*(?:de\s+\d{1,5}|/\s*\d{1,5})?\s*[-–—·|\[\]()]?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ExplicitPagePrefixFolioRegex = new(
        @"^\s*[-–—·|\[\]()]?\s*(?:p[áa]g\.?|p[áa]gina|page)\s*\d{1,5}",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex DecoratedDigitsFolioRegex = new(
        @"^\s*(?:[-–—·|\[\]()]\s*\d{1,5}\s*[-–—·|\[\]()]|\d{1,5}\s*(?:de|/)\s*\d{1,5})\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ChapterHeadingRegex = new(
        @"^(?:(?:cap[íi]tulo|chapter|parte|part|libro|book|acto|act|secci[óo]n|section|anexo|ap[ée]ndice|appendix)\s+(?:\d{1,3}|[ivxlcdm]{1,6}|[A-Z]|primer[oa]?|segund[oa]|tercer[oa]?|cuart[oa]|quint[oa]|sext[oa]|s[ée]ptim[oa]|octav[oa]|noven[oa]|d[ée]cim[oa]|uno|dos|tres|cuatro|cinco|[úu]nic[oa]|first|second|third|fourth|fifth|one|two|three)\b(?:\s*[:.\-–—]?\s*.*)?|(?:pr[óo]logo|prologue|ep[íi]logo|epilogue|introducci[óo]n|introduction|prefacio|preface|sumario|[íi]ndice(?:\s+general|\s+de\s+contenidos)?|contenido|contenidos|table\s+of\s+contents|contents|conclusi[óo]n|conclusiones|conslusi[óo]n|bibliograf[íi]a|bibliography|referencias|agradecimientos)(?:\s+(?:de\b|del\b|a\b|al\b|general\b)[\p{L}\s]{1,35}|\s*[:.\-–—]\s*.{1,45}|\.)?)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex BibliographySectionTitleRegex = new(
        @"^(?:bibliograf[íi]a|bibliography|referencias(?:\s+bibliogr[áa]ficas)?)\.?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex FirstLevelSubheadingRegex = new(
        @"^\d{1,2}\.\d{1,2}(?!\.\d)\.?\s*[\p{L}¿¡""“«]",
        RegexOptions.Compiled);

    private static readonly Regex StandaloneRomanHeadingRegex = new(
        @"^[IVXLCDM]{1,6}\.?$",
        RegexOptions.Compiled);

    private static readonly Regex TopLevelNumberedHeadingRegex = new(
        @"^\d{1,2}(?!\.\d)[.)]\s*[\p{L}¿¡""“«]",
        RegexOptions.Compiled);

    private static readonly Regex MultiLevelSubheadingRegex = new(
        @"^\d{1,2}(?:\.\d{1,2})+\.?\s*[\p{L}¿¡""“«]",
        RegexOptions.Compiled);

    private static readonly Regex AnyNumberedStartRegex = new(
        @"^\d{1,2}(?:\.\d{1,2})*[.)]\s+\S",
        RegexOptions.Compiled);

    private static readonly Regex TocSectionTitleRegex = new(
        @"^(?:sumario|[íi]ndice(?:\s+general|\s+de\s+contenidos)?|contenido|contenidos|table\s+of\s+contents|contents)\.?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex TocEntryLineRegex = new(
        @"^(?:.{2,}?\.{3,}\s*\d{1,4}|\d{1,2}(?:\.\d{1,2})*\.?\s+.{4,}?\s{2,}\d{1,4})\s*$",
        RegexOptions.Compiled);

    private static readonly Regex TocTrailingPageRegex = new(
        @"(?:\s*\.{2,}\s*\d{1,4}\s*$|\s{2,}\d{1,4}\s*$)",
        RegexOptions.Compiled);

    private static readonly Regex SpacedSingleLettersRegex = new(
        @"^(?:[\p{L}]\s+){2,}[\p{L}]\s*$",
        RegexOptions.Compiled);

    private static readonly Regex LeadingParenthesizedAuthorRegex = new(
        @"^\(\s*(?<author>[\p{L}][\p{L}\s.,'\-]{2,58})\s*\)\s*[-–—]\s*(?<rest>.+)$",
        RegexOptions.Compiled);

    private static readonly Regex BulletListStartRegex = new(
        @"^(?:[•◦▪▫●○►▸‣]|\*(?=\s)|[-–](?=\s))\s+(?<body>.+)$",
        RegexOptions.Compiled);

    private static readonly Regex LeadingTopNumberRegex = new(
        @"^(?<n>\d{1,2})(?!\.\d)[.)]\s+",
        RegexOptions.Compiled);

    private static readonly Regex MultiWhitespaceRegex = new(
        @"\s+",
        RegexOptions.Compiled);

    private static readonly Regex SceneBreakRegex = new(
        @"^\s*(?:(?:\*\s*){3,}|(?:[-–—]\s*){3,}|(?:~\s*){3,}|(?:•\s*){3,}|(?:#\s*){3,}|(?:·\s*){3,}|(?:=\s*){3,}|(?:§\s*){2,})\s*$",
        RegexOptions.Compiled);

    private static readonly Regex OrderedListStartRegex = new(
        @"^(?<num>\d{1,3})[.)]\s+(?<body>.+)$",
        RegexOptions.Compiled);

    private static readonly Regex FootnoteStartRegex = new(
        @"^(?:\[\d{1,3}\]|\(\d{1,3}\)|\d{1,3}[.)]\s+|[*†‡§]\s*)(?<body>.+)$",
        RegexOptions.Compiled);

    private static readonly Regex DigitsStripRegex = new(@"\d+", RegexOptions.Compiled);

    private static readonly HashSet<string> BogusAuthorTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "system", "admin", "administrator", "administrador", "user", "usuario",
        "owner", "propietario", "pc", "root", "guest", "invitado", "unknown",
        "desconocido", "none", "null", "n/a", "na", "microsoft", "windows",
        "microsoft office user", "usuario de windows", "usuario de microsoft office",
        "hp", "dell", "lenovo", "asus", "acer", "toshiba", "author", "autor"
    };

    public PdfToEpubConverterService(
        IPdfRendererService? pdfRenderer = null,
        IPageTextExtractor? ocrExtractor = null)
    {
        _pdfRenderer = pdfRenderer;
        _ocrExtractor = ocrExtractor;
    }

    [Flags]
    private enum InlineStyle
    {
        None = 0,
        Italic = 1,
        Bold = 2,
        BoldItalic = Italic | Bold
    }

    private sealed record StyledRun(string Text, InlineStyle Style);

    private sealed record ExtractedLine(
        int PageNumber,
        string Text,
        IReadOnlyList<StyledRun> Runs,
        double Left,
        double Right,
        double Bottom,
        double Top,
        double FontSize,
        double PageWidth,
        double PageHeight,
        int ColumnIndex = 0);

    private sealed record ExtractedImage(
        int PageNumber,
        double Top,
        double Bottom,
        byte[] Bytes,
        string Extension,
        string MimeType,
        string ContentHash);

    private enum BlockKind
    {
        Paragraph,
        Subheading,
        Quote,
        BulletListItem,
        OrderedListItem,
        Image,
        TocLink,
        SceneBreak
    }

    private enum HeadingKind
    {
        None,
        Chapter,
        Subheading
    }

    private sealed record ContentBlock(
        BlockKind Kind,
        string Text,
        IReadOnlyList<StyledRun>? Runs = null,
        string? TargetHref = null,
        string? ImageId = null,
        int ListNumber = 0);

    private sealed class EmbeddedImageAsset
    {
        public required string Id { get; init; }
        public required string Href { get; init; }
        public required string MimeType { get; init; }
        public required byte[] Bytes { get; init; }
    }

    private sealed class ChapterDraft
    {
        public required string Title { get; set; }
        public List<ContentBlock> Blocks { get; } = new();
        public List<string> Footnotes { get; } = new();

        public int ParagraphCount => Blocks.Count(b => b.Kind is BlockKind.Paragraph or BlockKind.Quote or BlockKind.BulletListItem or BlockKind.OrderedListItem or BlockKind.TocLink);
        public int TotalTextChars => Blocks.Sum(b => b.Text.Length);
    }

    private sealed class ExtractedBookContent
    {
        public List<ChapterDraft> Chapters { get; set; } = new();
        public List<EmbeddedImageAsset> Images { get; } = new();
        public bool AllowBoldSpans { get; set; } = true;
        public bool AllowItalicSpans { get; set; } = true;
    }

    public Task<PdfInspectionResult> InspectAsync(string pdfPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(pdfPath) || !File.Exists(pdfPath))
            throw new FileNotFoundException("El archivo PDF especificado no existe.", pdfPath);

        return Task.Run(() =>
        {
            using var fs = new FileStream(pdfPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            PdfDocument doc;
            try
            {
                doc = PdfDocument.Open(fs);
            }
            catch (PdfDocumentEncryptedException ex)
            {
                throw new InvalidOperationException(
                    "Este archivo PDF está protegido con contraseña y no puede convertirse sin desbloquearlo primero.", ex);
            }

            using (doc)
            {
                return InspectDocument(doc, pdfPath, cancellationToken);
            }
        }, cancellationToken);
    }

    private static PdfInspectionResult InspectDocument(PdfDocument doc, string pdfPath, CancellationToken cancellationToken)
    {
        int totalPages = doc.NumberOfPages;
        if (totalPages <= 0)
        {
            return new PdfInspectionResult
            {
                PageCount = 0,
                SampledPages = 0,
                HasSelectableText = false
            };
        }

        var sampleIndices = BuildSamplePageIndices(totalPages, maxSamples: 12);
        int totalChars = 0;
        int multiColumnPages = 0;
        int textPagesCount = 0;

        foreach (int pNum in sampleIndices)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = doc.GetPage(pNum);
            var words = page.GetWords().ToList();
            int chars = words.Sum(w => w.Text.Length);
            totalChars += chars;

            if (chars >= 80)
            {
                textPagesCount++;
                if (LooksLikeMultiColumnPage(words, page.Width))
                    multiColumnPages++;
            }
        }

        bool hasBookmarks = false;
        try
        {
            if (doc.TryGetBookmarks(out var bm) && bm?.Roots != null && bm.Roots.Count > 0)
                hasBookmarks = true;
        }
        catch { }

        double avgChars = sampleIndices.Count > 0 ? (double)totalChars / sampleIndices.Count : 0;
        bool hasSelectableText = avgChars >= 25 || textPagesCount >= Math.Max(1, sampleIndices.Count / 3);
        bool isComplex = textPagesCount >= 2 && ((double)multiColumnPages / textPagesCount) >= 0.4;

        string? author = CleanAuthorValue(doc.Information?.Author);
        if (string.IsNullOrWhiteSpace(author))
        {
            author = TryInferAuthorFromFileName(pdfPath);
        }

        string? title = CleanTitleValue(doc.Information?.Title);
        if (!string.IsNullOrWhiteSpace(title))
        {
            title = CleanDisplayTitle(title, author);
        }

        return new PdfInspectionResult
        {
            PageCount = totalPages,
            SampledPages = sampleIndices.Count,
            TotalExtractedChars = totalChars,
            HasBookmarks = hasBookmarks,
            HasSelectableText = hasSelectableText,
            IsComplexLayout = isComplex,
            DetectedTitle = title,
            DetectedAuthor = author
        };
    }

    public async Task<PdfConversionResult> ConvertAsync(
        PdfConversionOptions options,
        IProgress<PdfConversionProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (options == null) throw new ArgumentNullException(nameof(options));
        if (string.IsNullOrWhiteSpace(options.SourcePdfPath) || !File.Exists(options.SourcePdfPath))
            throw new FileNotFoundException("El archivo PDF original no existe.", options?.SourcePdfPath);

        Directory.CreateDirectory(options.OutputDirectory);

        // Apertura única del PDF: inspecciona metadatos/texto y, si es seleccionable, extrae el libro sin re-parsear el archivo.
        var (inspection, bookTitle, bookAuthor, preExtractedContent) = await Task.Run(() =>
        {
            using var fs = new FileStream(options.SourcePdfPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            PdfDocument doc;
            try
            {
                doc = PdfDocument.Open(fs);
            }
            catch (PdfDocumentEncryptedException ex)
            {
                throw new InvalidOperationException(
                    "Este archivo PDF está protegido con contraseña y no puede convertirse sin desbloquearlo primero.", ex);
            }

            using (doc)
            {
                var insp = InspectDocument(doc, options.SourcePdfPath, cancellationToken);
                if (insp.PageCount <= 0)
                    throw new InvalidOperationException("El archivo PDF no contiene páginas válidas.");

                string? author = options.HasExplicitAuthorOverride
                    ? CleanAuthorValue(options.AuthorOverride)
                    : (CleanAuthorValue(options.AuthorOverride)
                        ?? insp.DetectedAuthor
                        ?? TryInferAuthorFromTitleOrPath(options.TitleOverride ?? string.Empty, options.SourcePdfPath));

                string rawT = !string.IsNullOrWhiteSpace(options.TitleOverride)
                    ? options.TitleOverride!.Trim()
                    : (!string.IsNullOrWhiteSpace(insp.DetectedTitle)
                        ? insp.DetectedTitle!
                        : Path.GetFileNameWithoutExtension(options.SourcePdfPath));

                string title = CleanDisplayTitle(rawT, author);
                if (string.IsNullOrWhiteSpace(title))
                    title = Path.GetFileNameWithoutExtension(options.SourcePdfPath);

                ExtractedBookContent? extracted = insp.HasSelectableText
                    ? ExtractBookFromDocument(doc, title, progress, cancellationToken)
                    : null;

                return (insp, title, author, extracted);
            }
        }, cancellationToken);

        bool useOcr = false;
        ExtractedBookContent content;

        if (!inspection.HasSelectableText || preExtractedContent == null)
        {
            if (!options.UseOcrFallbackIfScanned || _pdfRenderer == null || _ocrExtractor == null || !_ocrExtractor.IsAvailable)
            {
                throw new InvalidOperationException(
                    "Este PDF está compuesto por imágenes escaneadas sin texto seleccionable y el modo OCR no fue activado o no está disponible.");
            }

            useOcr = true;
            content = new ExtractedBookContent
            {
                Chapters = await ExtractChaptersWithOcrAsync(options.SourcePdfPath, inspection.PageCount, bookTitle, progress, cancellationToken),
                AllowBoldSpans = false,
                AllowItalicSpans = false
            };
        }
        else
        {
            content = preExtractedContent;
        }

        content.Chapters = content.Chapters.Where(c => c.Blocks.Count > 0 || c.Footnotes.Count > 0).ToList();
        if (content.Chapters.Count == 0)
        {
            throw new InvalidOperationException("No se pudo extraer contenido de texto legible del PDF.");
        }

        (byte[] Bytes, string Ext, string Mime)? coverData = await TryLoadCoverBytesAsync(options, cancellationToken);

        string safeBaseName = SanitizeFileName(bookTitle);
        if (string.IsNullOrWhiteSpace(safeBaseName)) safeBaseName = "Libro";
        string finalPath = ResolveUniqueOutputPath(options.OutputDirectory, safeBaseName, ".epub");
        string tempPath = finalPath + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";

        try
        {
            progress?.Report(new PdfConversionProgress(inspection.PageCount, inspection.PageCount, "Empaquetando EPUB 3..."));

            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                WriteEpubArchive(tempPath, bookTitle, bookAuthor, options.Language, content, coverData);
            }, cancellationToken);

            // Auto-verificación estricta con VersOne.Epub antes de publicar el archivo final
            using (var verifiedBook = await EpubReader.OpenBookAsync(tempPath))
            {
                var readingOrder = await verifiedBook.GetReadingOrderAsync();
                if (readingOrder == null || readingOrder.Count == 0)
                    throw new InvalidOperationException("La validación interna del EPUB generado no encontró capítulos de lectura.");
            }

            File.Move(tempPath, finalPath, overwrite: false);

            return new PdfConversionResult
            {
                OutputEpubPath = finalPath,
                Title = bookTitle,
                Author = bookAuthor,
                ChapterCount = content.Chapters.Count,
                SourcePageCount = inspection.PageCount,
                UsedOcr = useOcr
            };
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
        }
    }

    private async Task<List<ChapterDraft>> ExtractChaptersWithOcrAsync(
        string pdfPath,
        int pageCount,
        string fallbackTitle,
        IProgress<PdfConversionProgress>? progress,
        CancellationToken ct)
    {
        var chapters = new List<ChapterDraft>();
        const int pagesPerSection = 12;
        ChapterDraft? current = null;

        for (int i = 0; i < pageCount; i++)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report(new PdfConversionProgress(i + 1, pageCount, $"Reconociendo texto OCR ({i + 1}/{pageCount})..."));

            if (current == null || (i > 0 && i % pagesPerSection == 0 && current.Blocks.Count >= 10))
            {
                int secNum = chapters.Count + 1;
                current = new ChapterDraft { Title = pageCount <= pagesPerSection ? fallbackTitle : $"Sección {secNum}" };
                chapters.Add(current);
            }

            byte[]? pageBytes = await _pdfRenderer!.RenderPageBytesAsync(pdfPath, i, targetWidth: 1400, cancellationToken: ct);
            if (pageBytes == null || pageBytes.Length == 0) continue;

            var ocr = await _ocrExtractor!.ExtractAsync(pageBytes, ct);
            if (ocr == null || string.IsNullOrWhiteSpace(ocr.FullText)) continue;

            foreach (string rawPara in ocr.FullText.Split(new[] { "\r\n\r\n", "\n\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                string cleaned = CollapseSpaces(rawPara.Replace("\r\n", " ").Replace('\n', ' '));
                if (!string.IsNullOrWhiteSpace(cleaned) && !PureFolioRegex.IsMatch(cleaned))
                {
                    current.Blocks.Add(new ContentBlock(BlockKind.Paragraph, cleaned));
                }
            }
        }

        return chapters;
    }

    private static ExtractedBookContent ExtractBookFromDocument(
        PdfDocument doc,
        string bookTitle,
        IProgress<PdfConversionProgress>? progress,
        CancellationToken ct)
    {
        int totalPages = doc.NumberOfPages;
        var allPagesLines = new List<List<ExtractedLine>>(totalPages);
        var allPagesImages = new List<List<ExtractedImage>>(totalPages);
        var bookmarkTitlesByPage = ExtractBookmarkMap(doc);

        for (int p = 1; p <= totalPages; p++)
        {
            ct.ThrowIfCancellationRequested();
            if (p == 1 || p == totalPages || p % 10 == 0)
            {
                progress?.Report(new PdfConversionProgress(p, totalPages, $"Analizando página {p} de {totalPages}..."));
            }

            var page = doc.GetPage(p);
            allPagesLines.Add(ExtractPageLines(page, p));
            allPagesImages.Add(ExtractPageImages(page, p));
        }

        var filteredLines = FilterHeadersAndFooters(allPagesLines);
        if (filteredLines.Count == 0) return new ExtractedBookContent();

        double bodyFontSize = ComputeMedian(filteredLines.Select(l => l.FontSize));
        if (bodyFontSize <= 0) bodyFontSize = 11.0;

        // Separar notas al pie de página antes de unir párrafos entre saltos de página
        var (bodyLines, footnotesByPage) = SeparateFootnotes(filteredLines, bodyFontSize);
        if (bodyLines.Count == 0) bodyLines = filteredLines;

        // Detectar si el PDF entero usa una fuente Bold o Italic como cuerpo por defecto
        var (allowBold, allowItalic) = ComputeEffectiveInlineStyles(bodyLines);

        // Pre-fusión de títulos y subtítulos que ocupan 2 a 4 líneas consecutivas
        var coalescedLines = CoalesceMultiLineHeadings(bodyLines, bodyFontSize);
        if (coalescedLines.Count == 0) return new ExtractedBookContent();

        // Filtrar imágenes repetidas en múltiples páginas (logos, encabezados gráficos, marcas de agua)
        var imagesByPage = FilterAndIndexEmbeddedImages(allPagesImages, out var embeddedAssets);

        // Márgenes de cuerpo para columnas completas (ColumnIndex == 0) o por columna
        var singleColLines = coalescedLines.Where(l => l.ColumnIndex == 0).ToList();
        var marginSample = singleColLines.Count >= 10 ? singleColLines : coalescedLines;
        double leftMargin = ComputePercentile(marginSample.Select(l => l.Left), 0.15);
        double rightMargin = ComputePercentile(marginSample.Select(l => l.Right), 0.85);

        var leftColLines = coalescedLines.Where(l => l.ColumnIndex == 1).ToList();
        var rightColLines = coalescedLines.Where(l => l.ColumnIndex == 2).ToList();
        double leftColLeftMargin = leftColLines.Count > 0 ? ComputePercentile(leftColLines.Select(l => l.Left), 0.15) : leftMargin;
        double leftColRightMargin = leftColLines.Count > 0 ? ComputePercentile(leftColLines.Select(l => l.Right), 0.85) : rightMargin;
        double rightColLeftMargin = rightColLines.Count > 0 ? ComputePercentile(rightColLines.Select(l => l.Left), 0.15) : leftMargin;
        double rightColRightMargin = rightColLines.Count > 0 ? ComputePercentile(rightColLines.Select(l => l.Right), 0.85) : rightMargin;

        var samePageGaps = new List<double>();
        for (int i = 1; i < coalescedLines.Count; i++)
        {
            if (coalescedLines[i].PageNumber == coalescedLines[i - 1].PageNumber &&
                coalescedLines[i].ColumnIndex == coalescedLines[i - 1].ColumnIndex)
            {
                double gap = coalescedLines[i - 1].Bottom - coalescedLines[i].Top;
                if (gap >= -2 && gap <= bodyFontSize * 4)
                    samePageGaps.Add(Math.Max(0, gap));
            }
        }
        double medianGap = samePageGaps.Count > 0 ? ComputeMedian(samePageGaps) : bodyFontSize * 0.35;

        bool hasExplicitBookmarks = bookmarkTitlesByPage.Count > 0;
        var chapters = new List<ChapterDraft>();
        ChapterDraft? currentChapter = null;
        var currentParaRuns = new List<StyledRun>();
        var currentParaLines = new List<ExtractedLine>();
        ExtractedLine? prevBodyLine = null;
        int lastBookmarkPageApplied = -1;
        bool inTocSection = false;
        bool inBibliographySection = false;
        int tocStartPage = -1;
        var emittedImagePages = new HashSet<string>(StringComparer.Ordinal);

        void EnsureCurrentChapter()
        {
            if (currentChapter == null)
            {
                currentChapter = new ChapterDraft
                {
                    Title = chapters.Count == 0 ? "Inicio" : $"Capítulo {chapters.Count + 1}"
                };
                chapters.Add(currentChapter);
            }
        }

        void FlushParagraph()
        {
            if (currentParaRuns.Count == 0)
            {
                currentParaLines.Clear();
                return;
            }

            string pText = CollapseSpaces(string.Concat(currentParaRuns.Select(r => r.Text)));
            var normalizedRuns = NormalizeRuns(currentParaRuns);
            var linesSnapshot = currentParaLines.ToList();
            currentParaRuns.Clear();
            currentParaLines.Clear();

            if (string.IsNullOrWhiteSpace(pText)) return;

            EnsureCurrentChapter();

            // Detectar cita en bloque (sangrada significativamente por ambos lados, multi-línea o en cursiva/centrada)
            bool hasMultipleIndentedLines = linesSnapshot.Count >= 2;
            bool isStyledSingleLineQuote = linesSnapshot.Count == 1 &&
                                           (normalizedRuns.All(r => r.Style.HasFlag(InlineStyle.Italic)) ||
                                            linesSnapshot[0].Left >= leftMargin + bodyFontSize * 2.2);
            bool isBlockQuote = (hasMultipleIndentedLines || isStyledSingleLineQuote) &&
                                linesSnapshot.All(l => l.ColumnIndex == 0) &&
                                rightMargin > leftMargin + bodyFontSize * 8 &&
                                linesSnapshot.All(l => l.Left >= leftMargin + bodyFontSize * 1.4 &&
                                                       l.Right <= rightMargin - bodyFontSize * 1.2) &&
                                !BulletListStartRegex.IsMatch(pText) &&
                                !OrderedListStartRegex.IsMatch(pText) &&
                                pText.Length >= 25;

            if (isBlockQuote)
            {
                currentChapter!.Blocks.Add(new ContentBlock(BlockKind.Quote, pText, normalizedRuns));
                return;
            }

            // Detectar viñeta de lista no ordenada (sin afectar raya española de diálogo '—')
            if (!inTocSection)
            {
                var bulletMatch = BulletListStartRegex.Match(pText);
                if (bulletMatch.Success && !pText.StartsWith("—"))
                {
                    string bodyText = bulletMatch.Groups["body"].Value.Trim();
                    int prefixLen = pText.Length - bodyText.Length;
                    var strippedRuns = TrimLeadingCharsFromRuns(normalizedRuns, prefixLen);
                    currentChapter!.Blocks.Add(new ContentBlock(BlockKind.BulletListItem, bodyText, strippedRuns));
                    return;
                }
            }

            currentChapter!.Blocks.Add(new ContentBlock(BlockKind.Paragraph, pText, normalizedRuns));
        }

        void EmitImagesAbove(int pageNumber, double minTop)
        {
            if (!imagesByPage.TryGetValue(pageNumber, out var imgs)) return;
            foreach (var img in imgs)
            {
                if (img.Top < minTop) continue;
                string key = $"{pageNumber}_{img.Top:F1}_{img.ContentHash}";
                if (!emittedImagePages.Add(key)) continue;

                FlushParagraph();
                EnsureCurrentChapter();
                if (embeddedAssets.TryGetValue(img.ContentHash, out var asset))
                {
                    currentChapter!.Blocks.Add(new ContentBlock(BlockKind.Image, "Ilustración", ImageId: asset.Id));
                }
            }
        }

        void EmitRemainingPageImages(int pageNumber)
        {
            if (!imagesByPage.TryGetValue(pageNumber, out var imgs)) return;
            foreach (var img in imgs)
            {
                string key = $"{pageNumber}_{img.Top:F1}_{img.ContentHash}";
                if (!emittedImagePages.Add(key)) continue;

                FlushParagraph();
                EnsureCurrentChapter();
                if (embeddedAssets.TryGetValue(img.ContentHash, out var asset))
                {
                    currentChapter!.Blocks.Add(new ContentBlock(BlockKind.Image, "Ilustración", ImageId: asset.Id));
                }
            }
        }

        void AttachPageFootnotes(int pageNumber)
        {
            if (!footnotesByPage.TryGetValue(pageNumber, out var notes) || notes.Count == 0)
                return;
            EnsureCurrentChapter();
            foreach (string fn in notes)
            {
                if (!string.IsNullOrWhiteSpace(fn))
                    currentChapter!.Footnotes.Add(fn);
            }
        }

        void AddSubheading(string subtitle)
        {
            FlushParagraph();
            string cleanSub = CollapseSpaces(subtitle);
            if (string.IsNullOrWhiteSpace(cleanSub)) return;

            EnsureCurrentChapter();
            currentChapter!.Blocks.Add(new ContentBlock(BlockKind.Subheading, cleanSub));
            prevBodyLine = null;
        }

        void StartNewChapter(string title)
        {
            FlushParagraph();
            string cleanTitle = CollapseSpaces(title);
            if (string.IsNullOrWhiteSpace(cleanTitle))
                cleanTitle = $"Capítulo {chapters.Count + 1}";

            if (currentChapter != null && currentChapter.Blocks.Count == 0)
            {
                if (!string.Equals(currentChapter.Title, "Inicio", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(currentChapter.Title, cleanTitle, StringComparison.OrdinalIgnoreCase))
                {
                    currentChapter.Blocks.Add(new ContentBlock(BlockKind.Subheading, cleanTitle));
                }
                else
                {
                    currentChapter.Title = cleanTitle;
                }
            }
            else
            {
                currentChapter = new ChapterDraft { Title = cleanTitle };
                chapters.Add(currentChapter);
            }

            inTocSection = TocSectionTitleRegex.IsMatch(cleanTitle);
            inBibliographySection = BibliographySectionTitleRegex.IsMatch(cleanTitle);
            if (inTocSection) tocStartPage = -1;
            prevBodyLine = null;
        }

        int currentPageTracked = -1;
        for (int i = 0; i < coalescedLines.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var line = coalescedLines[i];
            ExtractedLine? prevLine = i > 0 ? coalescedLines[i - 1] : null;
            ExtractedLine? nextLine = i + 1 < coalescedLines.Count ? coalescedLines[i + 1] : null;

            if (currentPageTracked != -1 && line.PageNumber != currentPageTracked)
            {
                EmitRemainingPageImages(currentPageTracked);
                AttachPageFootnotes(currentPageTracked);
            }
            currentPageTracked = line.PageNumber;

            if (line.ColumnIndex == 0)
            {
                EmitImagesAbove(line.PageNumber, line.Top);
            }

            // 1. Corte por marcador nativo del PDF al entrar a la página correspondiente
            if (hasExplicitBookmarks &&
                line.PageNumber != lastBookmarkPageApplied &&
                bookmarkTitlesByPage.TryGetValue(line.PageNumber, out string? bmTitle))
            {
                lastBookmarkPageApplied = line.PageNumber;
                StartNewChapter(bmTitle);

                if (MatchesBookmarkHeaderLine(line.Text, bmTitle))
                {
                    continue;
                }
            }
            else if (hasExplicitBookmarks &&
                     line.PageNumber == lastBookmarkPageApplied &&
                     currentChapter != null &&
                     currentChapter.Blocks.Count == 0 &&
                     currentParaRuns.Count == 0 &&
                     MatchesBookmarkHeaderLine(line.Text, currentChapter.Title))
            {
                continue;
            }

            // 2. Manejo especial dentro de SUMARIO / ÍNDICE
            if (inTocSection)
            {
                if (tocStartPage < 0) tocStartPage = line.PageNumber;
                bool isTocLine = TocEntryLineRegex.IsMatch(line.Text);
                bool wrapsIntoNextTocLine = !isTocLine &&
                                            nextLine != null &&
                                            nextLine.PageNumber == line.PageNumber &&
                                            TocEntryLineRegex.IsMatch(nextLine.Text);

                if (isTocLine || wrapsIntoNextTocLine)
                {
                    if (currentParaRuns.Count > 0)
                    {
                        AppendStyledLineWithDehyphenation(currentParaRuns, line.Runs);
                    }
                    else
                    {
                        currentParaRuns.AddRange(line.Runs);
                    }
                    currentParaLines.Add(line);

                    if (isTocLine)
                    {
                        FlushParagraph();
                        prevBodyLine = null;
                    }
                    else
                    {
                        prevBodyLine = line;
                    }
                    continue;
                }

                if (line.PageNumber > tocStartPage || ClassifyHeading(line, prevLine, nextLine, bodyFontSize, medianGap, bookTitle) != HeadingKind.None)
                {
                    inTocSection = false;
                }
            }

            // 2b. Dentro de BIBLIOGRAFÍA, conservar títulos de obras citadas como párrafos sin crear nuevos capítulos falsos
            if (inBibliographySection)
            {
                var bibHeading = ClassifyHeading(line, prevLine, nextLine, bodyFontSize, medianGap, bookTitle);
                bool explicitMajorAfterBib = ChapterHeadingRegex.IsMatch(line.Text.Trim()) &&
                                             !BibliographySectionTitleRegex.IsMatch(line.Text.Trim());
                if (!explicitMajorAfterBib && bibHeading != HeadingKind.None)
                {
                    FlushParagraph();
                    currentParaRuns.AddRange(line.Runs);
                    currentParaLines.Add(line);
                    FlushParagraph();
                    prevBodyLine = null;
                    continue;
                }
            }

            // 2c. Separadores de escena decorativos (* * *, ***, ~ ~ ~, — — —)
            if (!inTocSection && SceneBreakRegex.IsMatch(line.Text))
            {
                FlushParagraph();
                EnsureCurrentChapter();
                if (currentChapter!.Blocks.Count == 0 || currentChapter.Blocks[^1].Kind != BlockKind.SceneBreak)
                {
                    currentChapter.Blocks.Add(new ContentBlock(BlockKind.SceneBreak, string.Empty));
                }
                prevBodyLine = null;
                continue;
            }

            // 3. Detección jerárquica de capítulos (h1) y subtítulos (h2)
            if (!hasExplicitBookmarks)
            {
                var headingKind = ClassifyHeading(line, prevLine, nextLine, bodyFontSize, medianGap, bookTitle);
                if (headingKind == HeadingKind.Chapter)
                {
                    if ((line.PageNumber == 1 && currentChapter != null && chapters.Count == 1 && currentChapter.ParagraphCount == 0 && currentParaRuns.Count == 0) ||
                        (currentChapter != null && IsSameLeadingChapterNumber(currentChapter.Title, line.Text)))
                    {
                        AddSubheading(line.Text);
                    }
                    else
                    {
                        StartNewChapter(line.Text);
                    }
                    if (inTocSection && tocStartPage < 0) tocStartPage = line.PageNumber;
                    continue;
                }

                if (headingKind == HeadingKind.Subheading)
                {
                    AddSubheading(line.Text);
                    continue;
                }
            }
            else
            {
                if (ClassifyHeading(line, prevLine, nextLine, bodyFontSize, medianGap, bookTitle) == HeadingKind.Subheading)
                {
                    AddSubheading(line.Text);
                    continue;
                }
            }

            // 4. Reconstrucción de párrafos fluidos con estilos inline
            if (currentParaRuns.Count == 0)
            {
                currentParaRuns.AddRange(line.Runs);
                currentParaLines.Add(line);
                prevBodyLine = line;
                continue;
            }

            double effLeft = line.ColumnIndex == 1 ? leftColLeftMargin : (line.ColumnIndex == 2 ? rightColLeftMargin : leftMargin);
            double effRight = line.ColumnIndex == 1 ? leftColRightMargin : (line.ColumnIndex == 2 ? rightColRightMargin : rightMargin);

            bool startNewPara = ShouldStartNewParagraph(prevBodyLine!, line, bodyFontSize, medianGap, effLeft, effRight);
            if (startNewPara)
            {
                FlushParagraph();
                currentParaRuns.AddRange(line.Runs);
                currentParaLines.Add(line);
            }
            else
            {
                AppendStyledLineWithDehyphenation(currentParaRuns, line.Runs);
                currentParaLines.Add(line);
            }

            prevBodyLine = line;
        }

        FlushParagraph();
        if (currentPageTracked != -1)
        {
            EmitRemainingPageImages(currentPageTracked);
            AttachPageFootnotes(currentPageTracked);
        }

        var finalChapters = BalanceAndCleanChapters(chapters, bookTitle);
        UpgradeOrderedListsInChapters(finalChapters);
        LinkTocEntriesToChapters(finalChapters);

        var usedImageIds = finalChapters
            .SelectMany(c => c.Blocks)
            .Where(b => b.Kind == BlockKind.Image && !string.IsNullOrEmpty(b.ImageId))
            .Select(b => b.ImageId!)
            .ToHashSet(StringComparer.Ordinal);

        var result = new ExtractedBookContent
        {
            Chapters = finalChapters,
            AllowBoldSpans = allowBold,
            AllowItalicSpans = allowItalic
        };
        foreach (var asset in embeddedAssets.Values.Where(a => usedImageIds.Contains(a.Id)))
        {
            result.Images.Add(asset);
        }

        return result;
    }

    private static (List<ExtractedLine> BodyLines, Dictionary<int, List<string>> FootnotesByPage) SeparateFootnotes(
        List<ExtractedLine> lines,
        double bodyFontSize)
    {
        var body = new List<ExtractedLine>(lines.Count);
        var footnotes = new Dictionary<int, List<string>>();

        foreach (var pageGroup in lines.GroupBy(l => l.PageNumber))
        {
            var pLines = pageGroup.ToList();
            int splitIdx = pLines.Count;

            for (int i = pLines.Count - 1; i >= 0; i--)
            {
                var l = pLines[i];
                bool inLowerHalf = l.PageHeight <= 0 || l.Top <= l.PageHeight * 0.45;
                bool isSmallFont = l.FontSize >= 5.0 && l.FontSize <= bodyFontSize * 0.84;

                if (inLowerHalf && isSmallFont)
                {
                    splitIdx = i;
                }
                else
                {
                    break;
                }
            }

            int smallTailCount = pLines.Count - splitIdx;
            bool hasFootnoteMarker = smallTailCount > 0 && FootnoteStartRegex.IsMatch(pLines[splitIdx].Text.Trim());

            if (hasFootnoteMarker && smallTailCount <= 12)
            {
                for (int i = 0; i < splitIdx; i++)
                    body.Add(pLines[i]);

                var pageNotes = new List<string>();
                var currentNote = new StringBuilder();
                for (int i = splitIdx; i < pLines.Count; i++)
                {
                    string txt = pLines[i].Text.Trim();
                    if (FootnoteStartRegex.IsMatch(txt) && currentNote.Length > 0)
                    {
                        pageNotes.Add(CollapseSpaces(currentNote.ToString()));
                        currentNote.Clear();
                    }
                    AppendLineWithDehyphenation(currentNote, txt);
                }
                if (currentNote.Length > 0)
                    pageNotes.Add(CollapseSpaces(currentNote.ToString()));

                footnotes[pageGroup.Key] = pageNotes;
            }
            else
            {
                body.AddRange(pLines);
            }
        }

        return (body, footnotes);
    }

    private static (bool AllowBold, bool AllowItalic) ComputeEffectiveInlineStyles(List<ExtractedLine> lines)
    {
        long totalChars = 0;
        long boldChars = 0;
        long italicChars = 0;

        foreach (var l in lines)
        {
            foreach (var r in l.Runs)
            {
                int len = r.Text.Length;
                totalChars += len;
                if (r.Style.HasFlag(InlineStyle.Bold)) boldChars += len;
                if (r.Style.HasFlag(InlineStyle.Italic)) italicChars += len;
            }
        }

        if (totalChars == 0) return (false, false);

        // Si más del 65% del libro usa Bold o Italic por defecto en su tipografía base,
        // no envolver todo el texto normal en <strong> o <em>.
        bool allowBold = ((double)boldChars / totalChars) < 0.65;
        bool allowItalic = ((double)italicChars / totalChars) < 0.65;
        return (allowBold, allowItalic);
    }

    private static void UpgradeOrderedListsInChapters(List<ChapterDraft> chapters)
    {
        foreach (var ch in chapters)
        {
            if (TocSectionTitleRegex.IsMatch(ch.Title)) continue;

            for (int i = 0; i < ch.Blocks.Count; i++)
            {
                if (ch.Blocks[i].Kind != BlockKind.Paragraph) continue;
                var mFirst = OrderedListStartRegex.Match(ch.Blocks[i].Text);
                if (!mFirst.Success || !int.TryParse(mFirst.Groups["num"].Value, out int firstNum) || firstNum != 1)
                    continue;

                int end = i;
                int expected = 1;
                var parsedItems = new List<(int Index, int Num, string Body, IReadOnlyList<StyledRun>? Runs)>();

                for (int j = i; j < ch.Blocks.Count; j++)
                {
                    if (ch.Blocks[j].Kind != BlockKind.Paragraph) break;
                    var m = OrderedListStartRegex.Match(ch.Blocks[j].Text);
                    if (!m.Success || !int.TryParse(m.Groups["num"].Value, out int n) || n != expected)
                        break;

                    string body = m.Groups["body"].Value.Trim();
                    int prefixLen = ch.Blocks[j].Text.Length - body.Length;
                    var trimmedRuns = TrimLeadingCharsFromRuns(ch.Blocks[j].Runs, prefixLen);
                    parsedItems.Add((j, n, body, trimmedRuns));
                    end = j;
                    expected++;
                }

                if (parsedItems.Count >= 2)
                {
                    foreach (var item in parsedItems)
                    {
                        ch.Blocks[item.Index] = new ContentBlock(
                            BlockKind.OrderedListItem,
                            item.Body,
                            item.Runs,
                            ListNumber: item.Num);
                    }
                    i = end;
                }
            }
        }
    }

    private static void LinkTocEntriesToChapters(List<ChapterDraft> chapters)
    {
        for (int tocIdx = 0; tocIdx < chapters.Count; tocIdx++)
        {
            var tocCh = chapters[tocIdx];
            if (!TocSectionTitleRegex.IsMatch(tocCh.Title)) continue;

            for (int bIdx = 0; bIdx < tocCh.Blocks.Count; bIdx++)
            {
                var block = tocCh.Blocks[bIdx];
                if (block.Kind != BlockKind.Paragraph) continue;

                string cleanEntry = CollapseSpaces(TocTrailingPageRegex.Replace(block.Text, ""));
                if (cleanEntry.Length < 3) continue;

                string entrySig = NormalizeHeaderSignature(cleanEntry);
                if (entrySig.Length < 3) continue;

                int bestTarget = -1;
                int bestScore = 0;

                for (int targetIdx = 0; targetIdx < chapters.Count; targetIdx++)
                {
                    if (targetIdx == tocIdx) continue;
                    string chSig = NormalizeHeaderSignature(chapters[targetIdx].Title);
                    if (chSig.Length < 3) continue;

                    if (string.Equals(entrySig, chSig, StringComparison.OrdinalIgnoreCase))
                    {
                        bestTarget = targetIdx;
                        bestScore = 100;
                        break;
                    }

                    if (chSig.Contains(entrySig, StringComparison.OrdinalIgnoreCase) ||
                        entrySig.Contains(chSig, StringComparison.OrdinalIgnoreCase))
                    {
                        int score = Math.Min(entrySig.Length, chSig.Length);
                        if (score > bestScore && score >= 5)
                        {
                            bestScore = score;
                            bestTarget = targetIdx;
                        }
                    }
                }

                if (bestTarget >= 0)
                {
                    string href = $"chapter_{(bestTarget + 1):D3}.xhtml";
                    tocCh.Blocks[bIdx] = new ContentBlock(BlockKind.TocLink, cleanEntry, TargetHref: href);
                }
            }
        }
    }

    private static List<ExtractedLine> CoalesceMultiLineHeadings(List<ExtractedLine> lines, double bodyFontSize)
    {
        var result = new List<ExtractedLine>(lines.Count);
        int i = 0;

        while (i < lines.Count)
        {
            var first = lines[i];
            if (!IsHeadingCandidateForMerge(first, bodyFontSize))
            {
                result.Add(first);
                i++;
                continue;
            }

            var sb = new StringBuilder(first.Text.Trim());
            var runs = new List<StyledRun>(first.Runs);
            double left = first.Left;
            double right = first.Right;
            double bottom = first.Bottom;
            double top = first.Top;
            var prev = first;
            int mergedCount = 1;

            while (mergedCount < 4 && (i + mergedCount) < lines.Count)
            {
                var next = lines[i + mergedCount];
                if (!CanMergeHeadingContinuation(first, prev, next, sb.Length, bodyFontSize))
                    break;

                AppendLineWithDehyphenation(sb, next.Text);
                AppendStyledLineWithDehyphenation(runs, next.Runs);
                left = Math.Min(left, next.Left);
                right = Math.Max(right, next.Right);
                bottom = Math.Min(bottom, next.Bottom);
                top = Math.Max(top, next.Top);
                prev = next;
                mergedCount++;
            }

            if (mergedCount == 1)
            {
                result.Add(first);
            }
            else
            {
                result.Add(new ExtractedLine(
                    first.PageNumber,
                    CollapseSpaces(sb.ToString()),
                    NormalizeRuns(runs),
                    left,
                    right,
                    bottom,
                    top,
                    first.FontSize,
                    first.PageWidth,
                    first.PageHeight,
                    first.ColumnIndex));
            }

            i += mergedCount;
        }

        return result;
    }

    private static bool IsHeadingCandidateForMerge(ExtractedLine line, double bodyFontSize)
    {
        string text = line.Text.Trim();
        if (text.Length < 2 || text.Length > 105) return false;
        if (TocEntryLineRegex.IsMatch(text)) return false;
        if (SpacedSingleLettersRegex.IsMatch(text)) return false;
        if (SceneBreakRegex.IsMatch(text)) return false;

        if (line.FontSize >= bodyFontSize * 1.15) return true;
        if (ChapterHeadingRegex.IsMatch(text)) return true;
        if (TopLevelNumberedHeadingRegex.IsMatch(text) && (IsMostlyUppercase(text) || line.FontSize >= bodyFontSize * 1.08))
            return true;
        if (MultiLevelSubheadingRegex.IsMatch(text) && (IsMostlyUppercase(text) || line.FontSize >= bodyFontSize * 1.05))
            return true;
        if (CountLetters(text) >= 4 && text.Length <= 75 && IsMostlyUppercase(text, 0.88))
            return true;

        return false;
    }

    private static bool CanMergeHeadingContinuation(
        ExtractedLine first,
        ExtractedLine prev,
        ExtractedLine next,
        int currentLength,
        double bodyFontSize)
    {
        if (next.PageNumber != first.PageNumber || next.ColumnIndex != first.ColumnIndex) return false;

        string nextText = next.Text.Trim();
        if (nextText.Length < 2 || nextText.Length > 90) return false;
        if (currentLength + 1 + nextText.Length > 175) return false;
        if (TocEntryLineRegex.IsMatch(nextText)) return false;
        if (SpacedSingleLettersRegex.IsMatch(nextText)) return false;
        if (SceneBreakRegex.IsMatch(nextText)) return false;

        double fontTolerance = Math.Max(1.8, first.FontSize * 0.14);
        if (Math.Abs(next.FontSize - first.FontSize) > fontTolerance)
            return false;

        double vGap = prev.Bottom - next.Top;
        if (vGap > first.FontSize * 2.2 || vGap < -first.FontSize * 0.6)
            return false;

        if (StartsDistinctHeadingOrList(nextText))
            return false;

        bool firstAllCaps = CountLetters(first.Text) >= 3 && IsMostlyUppercase(first.Text, 0.82);
        bool nextAllCaps = CountLetters(nextText) >= 2 && IsMostlyUppercase(nextText, 0.82);

        if (first.FontSize < bodyFontSize * 1.15)
        {
            if (!firstAllCaps || !nextAllCaps)
                return false;
        }
        else
        {
            if (firstAllCaps && !nextAllCaps && nextText.Length > 45)
                return false;
        }

        string prevTrim = prev.Text.TrimEnd();
        if (prevTrim.Length > 0 && (prevTrim[^1] is '.' or '?' or '!') && !nextAllCaps && next.FontSize < bodyFontSize * 1.22)
            return false;

        return true;
    }

    private static bool StartsDistinctHeadingOrList(string text)
    {
        if (text.StartsWith('—') || text.StartsWith('–') || text.StartsWith("- ") ||
            text.StartsWith('•') || text.StartsWith("* "))
            return true;

        if (AnyNumberedStartRegex.IsMatch(text))
            return true;

        if (ChapterHeadingRegex.IsMatch(text) && !text.StartsWith("de ", StringComparison.OrdinalIgnoreCase))
            return true;

        return false;
    }

    private static bool IsSameLeadingChapterNumber(string currentChapterTitle, string candidateHeading)
    {
        return TryExtractLeadingTopNumber(currentChapterTitle, out int n1) &&
               TryExtractLeadingTopNumber(candidateHeading, out int n2) &&
               n1 == n2;
    }

    private static bool TryExtractLeadingTopNumber(string text, out int number)
    {
        number = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var m = LeadingTopNumberRegex.Match(text.Trim());
        return m.Success && int.TryParse(m.Groups["n"].Value, out number);
    }

    private static HeadingKind ClassifyHeading(
        ExtractedLine line,
        ExtractedLine? prevLine,
        ExtractedLine? nextLine,
        double bodyFontSize,
        double medianGap,
        string bookTitle)
    {
        string text = line.Text.Trim();
        if (text.Length < 2 || text.Length > 175) return HeadingKind.None;
        if (char.IsLower(text[0])) return HeadingKind.None;
        if (TocEntryLineRegex.IsMatch(text)) return HeadingKind.None;
        if (SpacedSingleLettersRegex.IsMatch(text)) return HeadingKind.None;
        if (SceneBreakRegex.IsMatch(text)) return HeadingKind.None;

        if (text.Equals(bookTitle, StringComparison.OrdinalIgnoreCase) && line.PageNumber > 2)
            return HeadingKind.None;

        char last = text[^1];
        if (last is ',' or ';')
            return HeadingKind.None;

        if (MultiLevelSubheadingRegex.IsMatch(text) && text.Length <= 135)
        {
            if (IsMostlyUppercase(text, 0.72) || line.FontSize >= bodyFontSize * 1.08 || text.Length <= 90)
                return HeadingKind.Subheading;
        }

        if (ChapterHeadingRegex.IsMatch(text))
            return HeadingKind.Chapter;

        if (StandaloneRomanHeadingRegex.IsMatch(text) && line.FontSize >= bodyFontSize * 1.18)
            return HeadingKind.Chapter;

        if (TopLevelNumberedHeadingRegex.IsMatch(text) && text.Length <= 145)
        {
            if (line.FontSize >= bodyFontSize * 1.14 || IsMostlyUppercase(text, 0.75))
                return HeadingKind.Chapter;
        }

        if (line.FontSize >= bodyFontSize * 1.25 && text.Length <= 150)
            return HeadingKind.Chapter;

        if (line.FontSize >= bodyFontSize * 1.13 && text.Length <= 120)
            return HeadingKind.Subheading;

        if (text.Length >= 5 && text.Length <= 85 && CountLetters(text) >= 4 && IsMostlyUppercase(text, 0.88))
        {
            bool separatedAbove = prevLine == null ||
                                  prevLine.PageNumber != line.PageNumber ||
                                  (prevLine.Bottom - line.Top) > Math.Max(medianGap * 1.35, bodyFontSize * 0.35) ||
                                  (prevLine.Text.Length > 0 && IsSentenceTerminator(prevLine.Text.TrimEnd()[^1]));

            bool separatedBelow = nextLine == null ||
                                  nextLine.PageNumber != line.PageNumber ||
                                  !IsMostlyUppercase(nextLine.Text, 0.80);

            if (separatedAbove && separatedBelow)
                return HeadingKind.Subheading;
        }

        return HeadingKind.None;
    }

    private static List<ChapterDraft> BalanceAndCleanChapters(List<ChapterDraft> rawChapters, string bookTitle)
    {
        if (rawChapters.Count == 0) return rawChapters;

        var cleaned = new List<ChapterDraft>(rawChapters.Count);
        for (int i = 0; i < rawChapters.Count; i++)
        {
            var ch = rawChapters[i];

            if (ch.Blocks.Count == 0 && ch.Footnotes.Count == 0)
            {
                if (i + 1 < rawChapters.Count && !string.Equals(ch.Title, "Inicio", StringComparison.OrdinalIgnoreCase))
                {
                    rawChapters[i + 1].Blocks.Insert(0, new ContentBlock(BlockKind.Subheading, ch.Title));
                }
                continue;
            }

            int paraChars = ch.Blocks.Where(b => b.Kind == BlockKind.Paragraph).Sum(b => b.Text.Length);
            bool hasImages = ch.Blocks.Any(b => b.Kind == BlockKind.Image);
            if (i == 0 && rawChapters.Count > 1 && !hasImages && ch.ParagraphCount <= 1 && paraChars < 30 &&
                !TocSectionTitleRegex.IsMatch(ch.Title))
            {
                continue;
            }

            cleaned.Add(ch);
        }

        if (cleaned.Count == 0)
            cleaned.AddRange(rawChapters.Where(c => c.Blocks.Count > 0));

        const int maxBlocksBeforeSubheadingSplit = 145;
        const int targetBlocksPerSubheadingSlice = 55;
        const int minRemainingBlocksForSplit = 20;

        var balanced = new List<ChapterDraft>(cleaned.Count + 4);
        foreach (var ch in cleaned)
        {
            if (ch.Blocks.Count <= maxBlocksBeforeSubheadingSplit)
            {
                balanced.Add(ch);
                continue;
            }

            bool hasFirstLevelSubs = ch.Blocks.Any(b => b.Kind == BlockKind.Subheading && FirstLevelSubheadingRegex.IsMatch(b.Text));
            bool hasSubheadings = hasFirstLevelSubs || ch.Blocks.Any(b => b.Kind == BlockKind.Subheading);
            if (hasSubheadings)
            {
                var currentSlice = new ChapterDraft { Title = ch.Title };
                balanced.Add(currentSlice);

                for (int idx = 0; idx < ch.Blocks.Count; idx++)
                {
                    var block = ch.Blocks[idx];
                    int remaining = ch.Blocks.Count - idx;
                    bool eligibleBoundary = block.Kind == BlockKind.Subheading &&
                                            (!hasFirstLevelSubs || FirstLevelSubheadingRegex.IsMatch(block.Text));

                    if (eligibleBoundary &&
                        currentSlice.ParagraphCount >= targetBlocksPerSubheadingSlice &&
                        remaining >= minRemainingBlocksForSplit)
                    {
                        currentSlice = new ChapterDraft { Title = block.Text };
                        balanced.Add(currentSlice);
                    }
                    else
                    {
                        currentSlice.Blocks.Add(block);
                    }
                }

                if (ch.Footnotes.Count > 0)
                    currentSlice.Footnotes.AddRange(ch.Footnotes);
            }
            else if (ch.ParagraphCount > 140)
            {
                var split = SplitLongPlainChapter(ch, string.Equals(ch.Title, "Inicio", StringComparison.OrdinalIgnoreCase) ? bookTitle : ch.Title, 65);
                if (ch.Footnotes.Count > 0 && split.Count > 0)
                    split[^1].Footnotes.AddRange(ch.Footnotes);
                balanced.AddRange(split);
            }
            else
            {
                balanced.Add(ch);
            }
        }

        if (balanced.Count == 1 && string.Equals(balanced[0].Title, "Inicio", StringComparison.OrdinalIgnoreCase))
        {
            balanced[0].Title = bookTitle;
        }

        return balanced;
    }

    private static List<ChapterDraft> SplitLongPlainChapter(ChapterDraft source, string baseTitle, int targetParagraphsPerSection)
    {
        var result = new List<ChapterDraft>();
        int sectionIdx = 1;
        int currentParaCount = 0;
        ChapterDraft current = new() { Title = $"{baseTitle} — Parte {sectionIdx}" };
        result.Add(current);

        foreach (var block in source.Blocks)
        {
            if (currentParaCount >= targetParagraphsPerSection && block.Kind == BlockKind.Paragraph)
            {
                sectionIdx++;
                current = new ChapterDraft { Title = $"{baseTitle} — Parte {sectionIdx}" };
                result.Add(current);
                currentParaCount = 0;
            }
            current.Blocks.Add(block);
            if (block.Kind is BlockKind.Paragraph or BlockKind.Quote or BlockKind.BulletListItem or BlockKind.OrderedListItem or BlockKind.TocLink)
                currentParaCount++;
        }

        return result;
    }

    private static bool ShouldStartNewParagraph(
        ExtractedLine prev,
        ExtractedLine curr,
        double bodyFontSize,
        double medianGap,
        double leftMargin,
        double rightMargin)
    {
        string currTrim = curr.Text.TrimStart();
        if (currTrim.StartsWith('—') || currTrim.StartsWith('–') || currTrim.StartsWith("- ") ||
            currTrim.StartsWith('•') || currTrim.StartsWith("* "))
        {
            return true;
        }

        string prevTrim = prev.Text.TrimEnd();
        bool prevEndsSentence = prevTrim.Length > 0 && IsSentenceTerminator(prevTrim[^1]);
        bool currStartsLower = currTrim.Length > 0 && char.IsLower(currTrim[0]);

        if (curr.PageNumber != prev.PageNumber || curr.ColumnIndex != prev.ColumnIndex)
        {
            if (!prevEndsSentence)
                return false;

            bool crossPageIndent = curr.Left > leftMargin + bodyFontSize * 0.85;
            bool crossPageShortPrev = rightMargin > leftMargin + bodyFontSize * 5 &&
                                      prev.Right < rightMargin - bodyFontSize * 2.6;
            return crossPageIndent || crossPageShortPrev;
        }

        double gap = prev.Bottom - curr.Top;
        if (!prevEndsSentence && currStartsLower && gap <= bodyFontSize * 1.45)
        {
            return false;
        }

        double threshold = Math.Max(medianGap * 1.65, medianGap + bodyFontSize * 0.45);
        if (gap > threshold)
            return true;

        bool currHasFirstLineIndent = curr.Left > leftMargin + bodyFontSize * 0.85;
        bool prevWasShortLine = rightMargin > leftMargin + bodyFontSize * 5 &&
                                prev.Right < rightMargin - bodyFontSize * 2.4;

        if (prevEndsSentence && (currHasFirstLineIndent || prevWasShortLine))
            return true;

        return false;
    }

    private static bool IsSentenceTerminator(char c)
        => c is '.' or '!' or '?' or ':' or '»' or '"' or '”' or '\'' or '’' or '…';

    internal static void AppendLineWithDehyphenation(StringBuilder sb, string nextLine)
    {
        if (string.IsNullOrWhiteSpace(nextLine)) return;
        string trimmedNext = nextLine.Trim();
        if (sb.Length >= 2)
        {
            char last = sb[^1];
            char beforeLast = sb[^2];

            if ((last == '-' || last == '\u00AD') &&
                char.IsLetter(beforeLast) &&
                trimmedNext.Length > 0 &&
                char.IsLower(trimmedNext[0]))
            {
                sb.Length -= 1;
                sb.Append(trimmedNext);
                return;
            }
        }

        if (sb.Length > 0 && !char.IsWhiteSpace(sb[^1]))
            sb.Append(' ');

        sb.Append(trimmedNext);
    }

    private static void AppendStyledLineWithDehyphenation(List<StyledRun> target, IReadOnlyList<StyledRun> nextRuns)
    {
        if (nextRuns.Count == 0) return;
        string nextFull = string.Concat(nextRuns.Select(r => r.Text)).TrimStart();
        if (string.IsNullOrWhiteSpace(nextFull)) return;

        bool dehyphenated = false;
        if (target.Count > 0)
        {
            string lastText = target[^1].Text;
            if (lastText.Length >= 2)
            {
                char last = lastText[^1];
                char beforeLast = lastText[^2];
                if ((last == '-' || last == '\u00AD') &&
                    char.IsLetter(beforeLast) &&
                    char.IsLower(nextFull[0]))
                {
                    target[^1] = target[^1] with { Text = lastText[..^1] };
                    dehyphenated = true;
                }
            }
        }

        if (!dehyphenated && target.Count > 0 && !target[^1].Text.EndsWith(' '))
        {
            target[^1] = target[^1] with { Text = target[^1].Text + " " };
        }

        foreach (var r in nextRuns)
        {
            if (string.IsNullOrEmpty(r.Text)) continue;
            if (target.Count > 0 && target[^1].Style == r.Style)
            {
                target[^1] = target[^1] with { Text = target[^1].Text + r.Text };
            }
            else
            {
                target.Add(r);
            }
        }
    }

    private static List<StyledRun> NormalizeRuns(List<StyledRun> runs)
    {
        var result = new List<StyledRun>(runs.Count);
        foreach (var r in runs)
        {
            string clean = StripInvalidXmlChars(r.Text);
            if (string.IsNullOrEmpty(clean)) continue;
            clean = MultiWhitespaceRegex.Replace(clean, " ");

            if (result.Count > 0 && result[^1].Style == r.Style)
            {
                string merged = result[^1].Text + clean;
                if (result[^1].Text.EndsWith(' ') && clean.StartsWith(' '))
                    merged = result[^1].Text + clean.TrimStart();
                result[^1] = result[^1] with { Text = merged };
            }
            else
            {
                result.Add(new StyledRun(clean, r.Style));
            }
        }

        if (result.Count > 0)
            result[0] = result[0] with { Text = result[0].Text.TrimStart() };
        if (result.Count > 0)
            result[^1] = result[^1] with { Text = result[^1].Text.TrimEnd() };

        return result.Where(r => r.Text.Length > 0).ToList();
    }

    private static List<StyledRun>? TrimLeadingCharsFromRuns(IReadOnlyList<StyledRun>? runs, int count)
    {
        if (runs == null || runs.Count == 0 || count <= 0) return runs?.ToList();

        int remaining = count;
        var result = new List<StyledRun>(runs.Count);
        foreach (var r in runs)
        {
            if (remaining <= 0)
            {
                result.Add(r);
                continue;
            }
            if (r.Text.Length <= remaining)
            {
                remaining -= r.Text.Length;
                continue;
            }
            result.Add(r with { Text = r.Text[remaining..] });
            remaining = 0;
        }
        return result;
    }

    private static List<ExtractedLine> ExtractPageLines(Page page, int pageNumber)
    {
        var rawLetters = page.Letters;
        if (rawLetters == null || rawLetters.Count == 0)
            return new List<ExtractedLine>();

        var cleanLetters = DeduplicateOverlappingLetters(rawLetters);
        var words = NearestNeighbourWordExtractor.Instance
            .GetWords(cleanLetters)
            .Where(w => !string.IsNullOrWhiteSpace(w.Text))
            .ToList();

        if (words.Count == 0) return new List<ExtractedLine>();

        bool isTwoColumn = LooksLikeMultiColumnPage(words, page.Width);
        if (!isTwoColumn)
        {
            return BuildLinesFromWords(words, pageNumber, page.Width, page.Height, columnIndex: 0);
        }

        // En páginas de 2 columnas: separar cabeceras/pies o líneas centradas que cruzan ambas columnas
        double midLeft = page.Width * 0.45;
        double midRight = page.Width * 0.55;
        var spanWords = new List<Word>();
        var leftWords = new List<Word>();
        var rightWords = new List<Word>();

        foreach (var w in words)
        {
            bool inEdgeBand = page.Height > 0 && (w.BoundingBox.Bottom >= page.Height * 0.86 || w.BoundingBox.Top <= page.Height * 0.14);
            bool crossesCenter = w.BoundingBox.Left < midLeft && w.BoundingBox.Right > midRight;
            if (inEdgeBand || crossesCenter)
            {
                spanWords.Add(w);
            }
            else if (w.BoundingBox.Right <= page.Width * 0.52)
            {
                leftWords.Add(w);
            }
            else
            {
                rightWords.Add(w);
            }
        }

        var spanLines = BuildLinesFromWords(spanWords, pageNumber, page.Width, page.Height, columnIndex: 0);
        var topSpan = spanLines.Where(l => l.Bottom >= page.Height * 0.5).ToList();
        var bottomSpan = spanLines.Where(l => l.Bottom < page.Height * 0.5).ToList();

        var combined = new List<ExtractedLine>(topSpan.Count + leftWords.Count + rightWords.Count + bottomSpan.Count);
        combined.AddRange(topSpan);
        combined.AddRange(BuildLinesFromWords(leftWords, pageNumber, page.Width, page.Height, columnIndex: 1));
        combined.AddRange(BuildLinesFromWords(rightWords, pageNumber, page.Width, page.Height, columnIndex: 2));
        combined.AddRange(bottomSpan);
        return combined;
    }

    private static List<ExtractedLine> BuildLinesFromWords(
        List<Word> words,
        int pageNumber,
        double pageWidth,
        double pageHeight,
        int columnIndex)
    {
        if (words.Count == 0) return new List<ExtractedLine>();

        double medianWordHeight = ComputeMedian(words.Select(w => Math.Max(1.0, w.BoundingBox.Height)));
        double lineTolerance = Math.Max(2.0, medianWordHeight * 0.48);

        var sorted = words.OrderByDescending(w => w.BoundingBox.Bottom).ThenBy(w => w.BoundingBox.Left).ToList();
        var buckets = new List<List<Word>>();

        foreach (var w in sorted)
        {
            List<Word>? targetBucket = null;
            double wBottom = w.BoundingBox.Bottom;
            foreach (var b in buckets)
            {
                double refBottom = b[0].BoundingBox.Bottom;
                if (Math.Abs(refBottom - wBottom) <= lineTolerance)
                {
                    targetBucket = b;
                    break;
                }
            }

            if (targetBucket == null)
            {
                buckets.Add(new List<Word> { w });
            }
            else
            {
                targetBucket.Add(w);
            }
        }

        var result = new List<ExtractedLine>(buckets.Count);
        foreach (var bucket in buckets.OrderByDescending(b => b.Average(w => w.BoundingBox.Bottom)))
        {
            var orderedWords = bucket.OrderBy(w => w.BoundingBox.Left).ToList();
            double fontSize = ComputeMedian(orderedWords.Select(EstimateWordFontSize));
            var sb = new StringBuilder();
            var runs = new List<StyledRun>();

            for (int i = 0; i < orderedWords.Count; i++)
            {
                string wordText = SanitizeDuplicateInitialCaps(orderedWords[i].Text);
                InlineStyle wordStyle = DetectWordStyle(orderedWords[i]);

                if (i > 0)
                {
                    double hGap = orderedWords[i].BoundingBox.Left - orderedWords[i - 1].BoundingBox.Right;
                    bool kerningSplit = hGap <= Math.Max(0.75, fontSize * 0.085) &&
                                        EndsWithLetter(orderedWords[i - 1].Text) &&
                                        StartsWithLowerLetter(wordText);
                    if (!kerningSplit)
                    {
                        sb.Append(' ');
                        if (runs.Count > 0)
                        {
                            runs[^1] = runs[^1] with { Text = runs[^1].Text + " " };
                        }
                    }
                }

                sb.Append(wordText);
                if (runs.Count > 0 && runs[^1].Style == wordStyle)
                {
                    runs[^1] = runs[^1] with { Text = runs[^1].Text + wordText };
                }
                else
                {
                    runs.Add(new StyledRun(wordText, wordStyle));
                }
            }

            string text = CollapseSpaces(sb.ToString());
            if (string.IsNullOrWhiteSpace(text)) continue;

            double left = orderedWords.Min(w => w.BoundingBox.Left);
            double right = orderedWords.Max(w => w.BoundingBox.Right);
            double bottom = orderedWords.Min(w => w.BoundingBox.Bottom);
            double top = orderedWords.Max(w => w.BoundingBox.Top);

            result.Add(new ExtractedLine(
                pageNumber,
                text,
                NormalizeRuns(runs),
                left,
                right,
                bottom,
                top,
                fontSize,
                pageWidth,
                pageHeight,
                columnIndex));
        }

        return result;
    }

    private static InlineStyle DetectWordStyle(Word word)
    {
        if (word.Letters == null || word.Letters.Count == 0)
            return InlineStyle.None;

        string? fontName = word.Letters[0].FontName;
        if (string.IsNullOrWhiteSpace(fontName))
            fontName = word.Letters[0].FontDetails?.Name;

        if (string.IsNullOrWhiteSpace(fontName))
            return InlineStyle.None;

        InlineStyle style = InlineStyle.None;
        if (fontName.Contains("Italic", StringComparison.OrdinalIgnoreCase) ||
            fontName.Contains("Oblique", StringComparison.OrdinalIgnoreCase) ||
            fontName.Contains("Slanted", StringComparison.OrdinalIgnoreCase) ||
            fontName.EndsWith("-It", StringComparison.OrdinalIgnoreCase))
        {
            style |= InlineStyle.Italic;
        }

        if (fontName.Contains("Bold", StringComparison.OrdinalIgnoreCase) ||
            fontName.Contains("Black", StringComparison.OrdinalIgnoreCase) ||
            fontName.Contains("Heavy", StringComparison.OrdinalIgnoreCase) ||
            fontName.Contains("Semibold", StringComparison.OrdinalIgnoreCase) ||
            fontName.Contains("Demi", StringComparison.OrdinalIgnoreCase) ||
            fontName.EndsWith("-Bd", StringComparison.OrdinalIgnoreCase))
        {
            style |= InlineStyle.Bold;
        }

        return style;
    }

    private static List<ExtractedImage> ExtractPageImages(Page page, int pageNumber)
    {
        var list = new List<ExtractedImage>();
        IEnumerable<IPdfImage> images;
        try
        {
            images = page.GetImages();
        }
        catch
        {
            return list;
        }

        foreach (var img in images)
        {
            try
            {
                if (img.IsImageMask) continue;
                if (img.WidthInSamples < 60 || img.HeightInSamples < 60) continue;
                if (img.BoundingBox.Width < 36 || img.BoundingBox.Height < 36) continue;

                // Ignorar fondos que cubren casi toda la página
                if (page.Width > 0 && page.Height > 0 &&
                    img.BoundingBox.Width >= page.Width * 0.88 &&
                    img.BoundingBox.Height >= page.Height * 0.88)
                {
                    continue;
                }

                byte[]? bytes = null;
                string ext = ".png";
                string mime = "image/png";

                if (img.TryGetPng(out var pngBytes) && pngBytes != null && pngBytes.Length >= 32 &&
                    pngBytes[0] == 0x89 && pngBytes[1] == 0x50)
                {
                    bytes = pngBytes;
                }
                else
                {
                    var raw = img.RawBytes;
                    if (raw.Length >= 32 && raw[0] == 0xFF && raw[1] == 0xD8 && raw[2] == 0xFF)
                    {
                        bytes = raw.ToArray();
                        ext = ".jpg";
                        mime = "image/jpeg";
                    }
                }

                if (bytes == null || bytes.Length < 32 || bytes.Length > 10 * 1024 * 1024)
                    continue;

                string hash = Convert.ToHexString(SHA256.HashData(bytes))[..16];
                list.Add(new ExtractedImage(pageNumber, img.BoundingBox.Top, img.BoundingBox.Bottom, bytes, ext, mime, hash));
            }
            catch
            {
                // Nunca abortar la conversión por una imagen CMYK/JBIG2 corrupta
            }
        }

        return list.OrderByDescending(i => i.Top).ToList();
    }

    private static Dictionary<int, List<ExtractedImage>> FilterAndIndexEmbeddedImages(
        List<List<ExtractedImage>> allPagesImages,
        out Dictionary<string, EmbeddedImageAsset> assets)
    {
        var pageOccurrences = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
        foreach (var pageImgs in allPagesImages)
        {
            foreach (var img in pageImgs)
            {
                if (!pageOccurrences.TryGetValue(img.ContentHash, out var set))
                {
                    set = new HashSet<int>();
                    pageOccurrences[img.ContentHash] = set;
                }
                set.Add(img.PageNumber);
            }
        }

        // Si una misma imagen se repite en 3 o más páginas, es un logo/adorno/marca de agua repetida
        var repeatedHashes = pageOccurrences
            .Where(kv => kv.Value.Count >= 3)
            .Select(kv => kv.Key)
            .ToHashSet(StringComparer.Ordinal);

        const int maxEmbeddedImageCount = 150;
        const long maxTotalEmbeddedImageBytes = 64L * 1024 * 1024;
        long accumulatedImageBytes = 0;

        assets = new Dictionary<string, EmbeddedImageAsset>(StringComparer.Ordinal);
        var byPage = new Dictionary<int, List<ExtractedImage>>();
        int counter = 0;

        foreach (var pageImgs in allPagesImages)
        {
            foreach (var img in pageImgs)
            {
                if (repeatedHashes.Contains(img.ContentHash)) continue;

                if (!assets.ContainsKey(img.ContentHash))
                {
                    if (counter >= maxEmbeddedImageCount || accumulatedImageBytes + img.Bytes.Length > maxTotalEmbeddedImageBytes)
                        continue;

                    counter++;
                    accumulatedImageBytes += img.Bytes.Length;
                    string id = $"fig_{counter:D3}";
                    assets[img.ContentHash] = new EmbeddedImageAsset
                    {
                        Id = id,
                        Href = $"images/{id}{img.Extension}",
                        MimeType = img.MimeType,
                        Bytes = img.Bytes
                    };
                }

                if (!byPage.TryGetValue(img.PageNumber, out var list))
                {
                    list = new List<ExtractedImage>();
                    byPage[img.PageNumber] = list;
                }
                list.Add(img);
            }
        }

        return byPage;
    }

    private static IReadOnlyList<Letter> DeduplicateOverlappingLetters(IReadOnlyList<Letter> letters)
    {
        if (letters.Count <= 1) return letters;

        var result = new List<Letter>(letters.Count);
        foreach (var curr in letters)
        {
            if (string.IsNullOrEmpty(curr.Value))
                continue;

            bool isDuplicate = false;
            int checkStart = Math.Max(0, result.Count - 6);
            for (int j = result.Count - 1; j >= checkStart; j--)
            {
                var prev = result[j];
                double maxH = Math.Max(1.0, Math.Max(prev.BoundingBox.Height, curr.BoundingBox.Height));
                if (Math.Abs(prev.StartBaseLine.Y - curr.StartBaseLine.Y) > maxH * 0.45)
                    continue;

                double minW = Math.Max(0.5, Math.Min(prev.BoundingBox.Width, curr.BoundingBox.Width));
                double overlapLeft = Math.Max(prev.BoundingBox.Left, curr.BoundingBox.Left);
                double overlapRight = Math.Min(prev.BoundingBox.Right, curr.BoundingBox.Right);
                double overlap = overlapRight - overlapLeft;

                if (overlap >= minW * 0.48 && HaveSameBaseLetter(prev.Value, curr.Value))
                {
                    result[j] = curr;
                    isDuplicate = true;
                    break;
                }
            }

            if (!isDuplicate)
                result.Add(curr);
        }

        return result;
    }

    internal static string SanitizeDuplicateInitialCaps(string word)
    {
        if (string.IsNullOrEmpty(word) || word.Length < 4)
            return word;

        char c0 = word[0];
        char c1 = word[1];
        char c2 = word[2];
        if (char.IsUpper(c0) && char.IsUpper(c1) && char.IsLower(c2) &&
            HaveSameBaseLetter(c0.ToString(), c1.ToString()))
        {
            return word[1..];
        }

        return word;
    }

    private static bool HaveSameBaseLetter(string a, string b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
        char ca = StripDiacritic(a.Trim()[0]);
        char cb = StripDiacritic(b.Trim()[0]);
        return char.IsLetterOrDigit(ca) && char.ToUpperInvariant(ca) == char.ToUpperInvariant(cb);
    }

    private static char StripDiacritic(char c)
    {
        string norm = c.ToString().Normalize(NormalizationForm.FormD);
        foreach (char ch in norm)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                return ch;
        }
        return c;
    }

    private static bool EndsWithLetter(string s)
        => !string.IsNullOrEmpty(s) && char.IsLetter(s[^1]);

    private static bool StartsWithLowerLetter(string s)
        => !string.IsNullOrEmpty(s) && char.IsLower(s[0]);

    private static double EstimateWordFontSize(Word word)
    {
        if (word.Letters != null && word.Letters.Count > 0)
        {
            double pt = ComputeMedian(word.Letters.Select(l => l.PointSize > 1.5 ? l.PointSize : l.BoundingBox.Height));
            if (pt > 1.0) return pt;
        }
        return Math.Max(1.0, word.BoundingBox.Height);
    }

    private static List<ExtractedLine> FilterHeadersAndFooters(List<List<ExtractedLine>> pagesLines)
    {
        int totalPages = pagesLines.Count;
        var allFlat = pagesLines.SelectMany(p => p).ToList();
        if (allFlat.Count == 0) return allFlat;

        double globalBodyFontSize = ComputeMedian(allFlat.Select(l => l.FontSize));
        if (globalBodyFontSize <= 0) globalBodyFontSize = 11.0;

        var topFreq = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var bottomFreq = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        if (totalPages >= 3)
        {
            foreach (var pLines in pagesLines)
            {
                var seenTop = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var seenBottom = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                for (int idx = 0; idx < pLines.Count; idx++)
                {
                    var l = pLines[idx];
                    if (l.FontSize > globalBodyFontSize * 1.18 || l.Text.Length > 110) continue;
                    if (TocEntryLineRegex.IsMatch(l.Text)) continue;

                    bool inTop = IsTopMarginCandidate(l, idx);
                    bool inBottom = IsBottomMarginCandidate(l, idx, pLines.Count);

                    if (inTop)
                    {
                        string sig = NormalizeHeaderSignature(l.Text);
                        if (sig.Length >= 3 && seenTop.Add(sig))
                            topFreq[sig] = topFreq.GetValueOrDefault(sig) + 1;
                    }
                    if (inBottom)
                    {
                        string sig = NormalizeHeaderSignature(l.Text);
                        if (sig.Length >= 3 && seenBottom.Add(sig))
                            bottomFreq[sig] = bottomFreq.GetValueOrDefault(sig) + 1;
                    }
                }
            }
        }

        const int repeatThreshold = 3;
        var output = new List<ExtractedLine>(allFlat.Count);

        foreach (var pLines in pagesLines)
        {
            for (int idx = 0; idx < pLines.Count; idx++)
            {
                var l = pLines[idx];
                bool inTop = IsTopMarginCandidate(l, idx);
                bool inBottom = IsBottomMarginCandidate(l, idx, pLines.Count);

                if (inBottom && IsStandaloneFolio(l, totalPages, isBottom: true, globalBodyFontSize))
                    continue;

                if (inTop && IsStandaloneFolio(l, totalPages, isBottom: false, globalBodyFontSize))
                    continue;

                if ((inTop || inBottom) && totalPages >= 3 && l.Text.Length <= 110 &&
                    l.FontSize <= globalBodyFontSize * 1.18 && !TocEntryLineRegex.IsMatch(l.Text))
                {
                    string sig = NormalizeHeaderSignature(l.Text);
                    if (sig.Length >= 3)
                    {
                        if (inTop && topFreq.GetValueOrDefault(sig) >= repeatThreshold)
                            continue;
                        if (inBottom && bottomFreq.GetValueOrDefault(sig) >= repeatThreshold)
                            continue;
                    }
                }

                output.Add(l);
            }
        }

        return output;
    }

    private static bool IsTopMarginCandidate(ExtractedLine l, int idx)
    {
        if (idx == 0) return true;
        if (l.PageHeight <= 0) return false;
        if (idx == 1 && l.Bottom >= l.PageHeight * 0.74) return true;
        return l.Bottom >= l.PageHeight * 0.84;
    }

    private static bool IsBottomMarginCandidate(ExtractedLine l, int idx, int countOnPage)
    {
        if (idx == countOnPage - 1) return true;
        if (l.PageHeight <= 0) return false;
        if (idx == countOnPage - 2 && l.Top <= l.PageHeight * 0.26) return true;
        return l.Top <= l.PageHeight * 0.16;
    }

    private static bool IsStandaloneFolio(ExtractedLine line, int totalPages, bool isBottom, double bodyFontSize)
    {
        string trimmed = line.Text.Trim();
        if (trimmed.Length == 0 || trimmed.Length > 28) return false;
        if (!PureFolioRegex.IsMatch(trimmed)) return false;

        if (ExplicitPagePrefixFolioRegex.IsMatch(trimmed) || DecoratedDigitsFolioRegex.IsMatch(trimmed))
            return true;

        if (isBottom)
            return true;

        if (line.FontSize > bodyFontSize * 1.20)
            return false;

        if (int.TryParse(trimmed.Trim('-', '–', '—', '·', '|', '.', ' '), out int num))
        {
            return num <= Math.Max(totalPages + 30, 20) && Math.Abs(num - line.PageNumber) <= 15;
        }

        return line.PageNumber <= 20;
    }

    private static string NormalizeHeaderSignature(string text)
    {
        string noDigits = DigitsStripRegex.Replace(text, "");
        return CollapseSpaces(noDigits).Trim(' ', '-', '–', '—', '·', '|', '.').ToLowerInvariant();
    }

    private static bool MatchesBookmarkHeaderLine(string lineText, string bookmarkTitle)
    {
        string lineSig = NormalizeHeaderSignature(lineText);
        string bmSig = NormalizeHeaderSignature(bookmarkTitle);
        if (lineSig.Length > 0 && string.Equals(lineSig, bmSig, StringComparison.OrdinalIgnoreCase))
            return true;

        if (PureFolioRegex.IsMatch(lineText.Trim()) &&
            TryExtractLeadingTopNumber(bookmarkTitle, out int bmNum) &&
            int.TryParse(lineText.Trim().Trim('.', '-', '–', '—', ' '), out int lineNum) &&
            bmNum == lineNum)
        {
            return true;
        }

        if (lineSig.Length >= 4 && bmSig.Length > lineSig.Length && bmSig.EndsWith(lineSig, StringComparison.OrdinalIgnoreCase))
            return true;

        return false;
    }

    private static int CountLetters(string text)
    {
        int count = 0;
        foreach (char c in text)
        {
            if (char.IsLetter(c)) count++;
        }
        return count;
    }

    private static bool IsMostlyUppercase(string text, double minRatio = 0.80)
    {
        int letters = 0;
        int upper = 0;
        foreach (char c in text)
        {
            if (char.IsLetter(c))
            {
                letters++;
                if (char.IsUpper(c)) upper++;
            }
        }
        return letters >= 2 && ((double)upper / letters) >= minRatio;
    }

    private static Dictionary<int, string> ExtractBookmarkMap(PdfDocument doc)
    {
        var map = new Dictionary<int, string>();
        try
        {
            if (!doc.TryGetBookmarks(out var bookmarks) || bookmarks?.Roots == null)
                return map;

            void Traverse(IEnumerable<BookmarkNode> nodes, int depth)
            {
                if (depth > 1) return;
                foreach (var node in nodes)
                {
                    if (node is DocumentBookmarkNode docNode &&
                        docNode.PageNumber >= 1 &&
                        docNode.PageNumber <= doc.NumberOfPages &&
                        !string.IsNullOrWhiteSpace(docNode.Title))
                    {
                        if (!map.ContainsKey(docNode.PageNumber))
                            map[docNode.PageNumber] = docNode.Title.Trim();
                    }
                    if (node.Children != null && node.Children.Count > 0)
                        Traverse(node.Children, depth + 1);
                }
            }

            Traverse(bookmarks.Roots, 0);
        }
        catch { }

        return map;
    }

    private static bool LooksLikeMultiColumnPage(List<Word> words, double pageWidth)
    {
        if (pageWidth <= 100 || words.Count < 40) return false;
        double leftBound = pageWidth * 0.46;
        double rightBound = pageWidth * 0.54;

        int leftWords = 0, rightWords = 0, crossingCenter = 0;
        foreach (var w in words)
        {
            if (w.BoundingBox.Right <= leftBound) leftWords++;
            else if (w.BoundingBox.Left >= rightBound) rightWords++;
            else crossingCenter++;
        }

        return leftWords >= 18 && rightWords >= 18 && crossingCenter <= Math.Max(3, words.Count * 0.04);
    }

    private async Task<(byte[] Bytes, string Ext, string Mime)?> TryLoadCoverBytesAsync(
        PdfConversionOptions options,
        CancellationToken ct)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(options.CoverImagePath) && File.Exists(options.CoverImagePath))
            {
                string ext = Path.GetExtension(options.CoverImagePath).ToLowerInvariant();
                string mime = ext switch
                {
                    ".png" => "image/png",
                    ".webp" => "image/webp",
                    _ => "image/jpeg"
                };
                string normExt = mime == "image/png" ? ".png" : (mime == "image/webp" ? ".webp" : ".jpg");
                byte[] bytes = await File.ReadAllBytesAsync(options.CoverImagePath, ct);
                if (bytes.Length > 0) return (bytes, normExt, mime);
            }

            if (_pdfRenderer != null)
            {
                byte[]? rendered = await _pdfRenderer.RenderPageBytesAsync(options.SourcePdfPath, 0, targetWidth: 900, cancellationToken: ct);
                if (rendered != null && rendered.Length > 0)
                {
                    bool isPng = rendered.Length >= 4 && rendered[0] == 0x89 && rendered[1] == 0x50;
                    return isPng ? (rendered, ".png", "image/png") : (rendered, ".jpg", "image/jpeg");
                }
            }
        }
        catch { }

        return null;
    }

    private static void WriteEpubArchive(
        string outputEpubPath,
        string title,
        string? author,
        string language,
        ExtractedBookContent content,
        (byte[] Bytes, string Ext, string Mime)? coverData)
    {
        var chapters = content.Chapters;
        string bookUuid = $"urn:uuid:{Guid.NewGuid():D}";
        string lang = string.IsNullOrWhiteSpace(language) ? "es" : language.Trim();
        string? cleanCreator = CleanAuthorValue(author);
        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var imageAssetsById = content.Images.ToDictionary(a => a.Id, StringComparer.Ordinal);

        using var fs = new FileStream(outputEpubPath, FileMode.Create, FileAccess.Write, FileShare.None);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);

        var mimeEntry = zip.CreateEntry("mimetype", CompressionLevel.NoCompression);
        using (var w = new StreamWriter(mimeEntry.Open(), utf8NoBom))
        {
            w.Write("application/epub+zip");
        }

        var containerEntry = zip.CreateEntry("META-INF/container.xml", CompressionLevel.Optimal);
        using (var w = new StreamWriter(containerEntry.Open(), utf8NoBom))
        {
            w.Write("""
                <?xml version="1.0" encoding="UTF-8"?>
                <container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container">
                  <rootfiles>
                    <rootfile full-path="OEBPS/content.opf" media-type="application/oebps-package+xml"/>
                  </rootfiles>
                </container>
                """);
        }

        var cssEntry = zip.CreateEntry("OEBPS/styles.css", CompressionLevel.Optimal);
        using (var w = new StreamWriter(cssEntry.Open(), utf8NoBom))
        {
            w.Write("""
                body { line-height: 1.65; margin: 1.2em; text-align: justify; }
                h1 { font-size: 1.45em; margin: 0.8em 0 1em 0; text-align: left; line-height: 1.3; }
                h2 { font-size: 1.16em; margin: 1.35em 0 0.55em 0; text-align: left; line-height: 1.35; font-weight: 600; }
                p { margin: 0 0 0.85em 0; text-indent: 0; }
                blockquote { margin: 1em 1.4em; padding-left: 0.9em; border-left: 3px solid currentColor; opacity: 0.92; font-style: italic; }
                ul, ol { margin: 0.5em 0 1em 1.4em; padding-left: 0.8em; }
                li { margin-bottom: 0.45em; }
                figure.epub-figure { margin: 1.2em auto; text-align: center; }
                figure.epub-figure img { max-width: 100%; height: auto; display: inline-block; border-radius: 4px; }
                section.footnotes { margin-top: 2em; font-size: 0.88em; opacity: 0.88; }
                section.footnotes hr { border: 0; border-top: 1px solid currentColor; opacity: 0.25; margin-bottom: 0.8em; }
                hr.scene-break { border: 0; text-align: center; margin: 1.6em auto; width: 35%; border-top: 1px solid currentColor; opacity: 0.35; }
                """);
        }

        string? coverHref = null;
        if (coverData.HasValue)
        {
            coverHref = $"images/cover{coverData.Value.Ext}";
            var coverEntry = zip.CreateEntry($"OEBPS/{coverHref}", CompressionLevel.Optimal);
            using var cs = coverEntry.Open();
            cs.Write(coverData.Value.Bytes, 0, coverData.Value.Bytes.Length);
        }

        foreach (var asset in content.Images)
        {
            var imgEntry = zip.CreateEntry($"OEBPS/{asset.Href}", CompressionLevel.Optimal);
            using var ims = imgEntry.Open();
            ims.Write(asset.Bytes, 0, asset.Bytes.Length);
        }

        for (int i = 0; i < chapters.Count; i++)
        {
            string fileName = $"chapter_{(i + 1):D3}.xhtml";
            var ch = chapters[i];
            var entry = zip.CreateEntry($"OEBPS/{fileName}", CompressionLevel.Optimal);
            using var w = new StreamWriter(entry.Open(), utf8NoBom);

            string safeChTitle = XmlEscape(ch.Title);
            w.WriteLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            w.WriteLine("<!DOCTYPE html>");
            w.WriteLine($"<html xmlns=\"http://www.w3.org/1999/xhtml\" xml:lang=\"{XmlEscape(lang)}\">");
            w.WriteLine("<head>");
            w.WriteLine("  <meta charset=\"utf-8\" />");
            w.WriteLine($"  <title>{safeChTitle}</title>");
            w.WriteLine("  <link rel=\"stylesheet\" type=\"text/css\" href=\"styles.css\" />");
            w.WriteLine("</head>");
            w.WriteLine("<body>");
            w.WriteLine($"  <h1>{safeChTitle}</h1>");

            int bIdx = 0;
            while (bIdx < ch.Blocks.Count)
            {
                var block = ch.Blocks[bIdx];
                if (block.Kind == BlockKind.BulletListItem)
                {
                    w.WriteLine("  <ul>");
                    while (bIdx < ch.Blocks.Count && ch.Blocks[bIdx].Kind == BlockKind.BulletListItem)
                    {
                        var li = ch.Blocks[bIdx];
                        w.WriteLine($"    <li>{RenderInlineHtml(li, content.AllowBoldSpans, content.AllowItalicSpans)}</li>");
                        bIdx++;
                    }
                    w.WriteLine("  </ul>");
                    continue;
                }

                if (block.Kind == BlockKind.OrderedListItem)
                {
                    int startAttr = block.ListNumber > 1 ? block.ListNumber : 1;
                    w.WriteLine(startAttr > 1 ? $"  <ol start=\"{startAttr}\">" : "  <ol>");
                    while (bIdx < ch.Blocks.Count && ch.Blocks[bIdx].Kind == BlockKind.OrderedListItem)
                    {
                        var li = ch.Blocks[bIdx];
                        w.WriteLine($"    <li>{RenderInlineHtml(li, content.AllowBoldSpans, content.AllowItalicSpans)}</li>");
                        bIdx++;
                    }
                    w.WriteLine("  </ol>");
                    continue;
                }

                switch (block.Kind)
                {
                    case BlockKind.Subheading:
                        w.WriteLine($"  <h2>{XmlEscape(block.Text)}</h2>");
                        break;
                    case BlockKind.Quote:
                        w.WriteLine($"  <blockquote><p>{RenderInlineHtml(block, content.AllowBoldSpans, content.AllowItalicSpans)}</p></blockquote>");
                        break;
                    case BlockKind.Image:
                        if (!string.IsNullOrEmpty(block.ImageId) && imageAssetsById.TryGetValue(block.ImageId, out var asset))
                        {
                            w.WriteLine($"  <figure class=\"epub-figure\"><img src=\"{XmlEscape(asset.Href)}\" alt=\"{XmlEscape(block.Text)}\" /></figure>");
                        }
                        break;
                    case BlockKind.TocLink:
                        w.WriteLine($"  <p class=\"toc-entry\"><a href=\"{XmlEscape(block.TargetHref)}\">{XmlEscape(block.Text)}</a></p>");
                        break;
                    case BlockKind.SceneBreak:
                        w.WriteLine("  <hr class=\"scene-break\" />");
                        break;
                    default:
                        w.WriteLine($"  <p>{RenderInlineHtml(block, content.AllowBoldSpans, content.AllowItalicSpans)}</p>");
                        break;
                }
                bIdx++;
            }

            if (ch.Footnotes.Count > 0)
            {
                w.WriteLine("  <section class=\"footnotes\">");
                w.WriteLine("    <hr />");
                w.WriteLine("    <ol>");
                foreach (string fn in ch.Footnotes)
                {
                    string cleanFn = FootnoteStartRegex.Replace(fn, "${body}").Trim();
                    w.WriteLine($"      <li>{XmlEscape(string.IsNullOrWhiteSpace(cleanFn) ? fn : cleanFn)}</li>");
                }
                w.WriteLine("    </ol>");
                w.WriteLine("  </section>");
            }

            w.WriteLine("</body>");
            w.WriteLine("</html>");
        }

        var navEntry = zip.CreateEntry("OEBPS/nav.xhtml", CompressionLevel.Optimal);
        using (var w = new StreamWriter(navEntry.Open(), utf8NoBom))
        {
            w.WriteLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            w.WriteLine("<!DOCTYPE html>");
            w.WriteLine($"<html xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:epub=\"http://www.idpf.org/2007/ops\" xml:lang=\"{XmlEscape(lang)}\">");
            w.WriteLine($"<head><meta charset=\"utf-8\" /><title>{XmlEscape(title)}</title></head>");
            w.WriteLine("<body>");
            w.WriteLine("  <nav epub:type=\"toc\" id=\"toc\">");
            w.WriteLine($"    <h1>{XmlEscape(title)}</h1>");
            w.WriteLine("    <ol>");
            for (int i = 0; i < chapters.Count; i++)
            {
                string fileName = $"chapter_{(i + 1):D3}.xhtml";
                w.WriteLine($"      <li><a href=\"{fileName}\">{XmlEscape(chapters[i].Title)}</a></li>");
            }
            w.WriteLine("    </ol>");
            w.WriteLine("  </nav>");
            w.WriteLine("</body>");
            w.WriteLine("</html>");
        }

        var ncxEntry = zip.CreateEntry("OEBPS/toc.ncx", CompressionLevel.Optimal);
        using (var w = new StreamWriter(ncxEntry.Open(), utf8NoBom))
        {
            w.WriteLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            w.WriteLine("<ncx xmlns=\"http://www.daisy.org/z3986/2005/ncx/\" version=\"2005-1\">");
            w.WriteLine($"  <head><meta name=\"dtb:uid\" content=\"{XmlEscape(bookUuid)}\"/></head>");
            w.WriteLine($"  <docTitle><text>{XmlEscape(title)}</text></docTitle>");
            w.WriteLine("  <navMap>");
            for (int i = 0; i < chapters.Count; i++)
            {
                string fileName = $"chapter_{(i + 1):D3}.xhtml";
                w.WriteLine($"    <navPoint id=\"nav_{i + 1}\" playOrder=\"{i + 1}\">");
                w.WriteLine($"      <navLabel><text>{XmlEscape(chapters[i].Title)}</text></navLabel>");
                w.WriteLine($"      <content src=\"{fileName}\"/>");
                w.WriteLine("    </navPoint>");
            }
            w.WriteLine("  </navMap>");
            w.WriteLine("</ncx>");
        }

        var opfEntry = zip.CreateEntry("OEBPS/content.opf", CompressionLevel.Optimal);
        using (var w = new StreamWriter(opfEntry.Open(), utf8NoBom))
        {
            string modifiedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
            w.WriteLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            w.WriteLine("<package xmlns=\"http://www.idpf.org/2007/opf\" unique-identifier=\"BookId\" version=\"3.0\">");
            w.WriteLine("  <metadata xmlns:dc=\"http://purl.org/dc/elements/1.1/\">");
            w.WriteLine($"    <dc:identifier id=\"BookId\">{XmlEscape(bookUuid)}</dc:identifier>");
            w.WriteLine($"    <dc:title>{XmlEscape(title)}</dc:title>");
            if (!string.IsNullOrWhiteSpace(cleanCreator))
            {
                w.WriteLine($"    <dc:creator>{XmlEscape(cleanCreator)}</dc:creator>");
            }
            w.WriteLine($"    <dc:language>{XmlEscape(lang)}</dc:language>");
            w.WriteLine($"    <meta property=\"dcterms:modified\">{modifiedUtc}</meta>");
            if (coverHref != null)
            {
                w.WriteLine("    <meta name=\"cover\" content=\"cover-img\"/>");
            }
            w.WriteLine("  </metadata>");
            w.WriteLine("  <manifest>");
            w.WriteLine("    <item id=\"nav\" href=\"nav.xhtml\" media-type=\"application/xhtml+xml\" properties=\"nav\"/>");
            w.WriteLine("    <item id=\"ncx\" href=\"toc.ncx\" media-type=\"application/x-dtbncx+xml\"/>");
            w.WriteLine("    <item id=\"css\" href=\"styles.css\" media-type=\"text/css\"/>");
            if (coverHref != null && coverData.HasValue)
            {
                w.WriteLine($"    <item id=\"cover-img\" href=\"{coverHref}\" media-type=\"{coverData.Value.Mime}\" properties=\"cover-image\"/>");
            }
            foreach (var asset in content.Images)
            {
                w.WriteLine($"    <item id=\"{XmlEscape(asset.Id)}\" href=\"{XmlEscape(asset.Href)}\" media-type=\"{XmlEscape(asset.MimeType)}\"/>");
            }
            for (int i = 0; i < chapters.Count; i++)
            {
                string fileName = $"chapter_{(i + 1):D3}.xhtml";
                w.WriteLine($"    <item id=\"ch_{(i + 1):D3}\" href=\"{fileName}\" media-type=\"application/xhtml+xml\"/>");
            }
            w.WriteLine("  </manifest>");
            w.WriteLine("  <spine toc=\"ncx\">");
            for (int i = 0; i < chapters.Count; i++)
            {
                w.WriteLine($"    <itemref idref=\"ch_{(i + 1):D3}\"/>");
            }
            w.WriteLine("  </spine>");
            w.WriteLine("</package>");
        }
    }

    private static string RenderInlineHtml(ContentBlock block, bool allowBold, bool allowItalic)
    {
        if (block.Runs == null || block.Runs.Count == 0 || (!allowBold && !allowItalic))
            return XmlEscape(block.Text);

        var sb = new StringBuilder();
        foreach (var run in block.Runs)
        {
            if (string.IsNullOrEmpty(run.Text)) continue;

            InlineStyle eff = InlineStyle.None;
            if (allowBold && run.Style.HasFlag(InlineStyle.Bold)) eff |= InlineStyle.Bold;
            if (allowItalic && run.Style.HasFlag(InlineStyle.Italic)) eff |= InlineStyle.Italic;

            if (eff == InlineStyle.None || string.IsNullOrWhiteSpace(run.Text))
            {
                sb.Append(XmlEscape(run.Text));
                continue;
            }

            // Mantener los espacios de borde fuera de <strong> / <em> para HTML limpio
            int lead = 0;
            while (lead < run.Text.Length && char.IsWhiteSpace(run.Text[lead])) lead++;
            int trail = run.Text.Length;
            while (trail > lead && char.IsWhiteSpace(run.Text[trail - 1])) trail--;

            if (lead > 0) sb.Append(XmlEscape(run.Text[..lead]));
            string core = XmlEscape(run.Text[lead..trail]);

            if (eff == InlineStyle.BoldItalic)
                sb.Append("<strong><em>").Append(core).Append("</em></strong>");
            else if (eff == InlineStyle.Bold)
                sb.Append("<strong>").Append(core).Append("</strong>");
            else
                sb.Append("<em>").Append(core).Append("</em>");

            if (trail < run.Text.Length) sb.Append(XmlEscape(run.Text[trail..]));
        }

        string rendered = sb.ToString();
        return rendered.Length > 0 ? rendered : XmlEscape(block.Text);
    }

    private static List<int> BuildSamplePageIndices(int totalPages, int maxSamples)
    {
        if (totalPages <= maxSamples)
            return Enumerable.Range(1, totalPages).ToList();

        var set = new SortedSet<int> { 1, totalPages };
        double step = (double)(totalPages - 1) / (maxSamples - 1);
        for (int i = 1; i < maxSamples - 1; i++)
        {
            int idx = Math.Clamp(1 + (int)Math.Round(i * step), 1, totalPages);
            set.Add(idx);
        }
        return set.ToList();
    }

    private static string? CleanMetadataValue(string? val)
    {
        if (string.IsNullOrWhiteSpace(val)) return null;
        string cleaned = CollapseSpaces(val).Trim();
        return cleaned.Length > 0 ? cleaned : null;
    }

    private static string? CleanTitleValue(string? val)
    {
        string? cleaned = CleanMetadataValue(val);
        if (string.IsNullOrWhiteSpace(cleaned)) return null;

        string unwrapped = cleaned.Trim('(', ')', ' ');
        if (unwrapped.StartsWith("Microsoft Word -", StringComparison.OrdinalIgnoreCase) ||
            unwrapped.StartsWith("Untitled", StringComparison.OrdinalIgnoreCase) ||
            unwrapped.StartsWith("Sin título", StringComparison.OrdinalIgnoreCase) ||
            unwrapped.StartsWith("Documento", StringComparison.OrdinalIgnoreCase) ||
            unwrapped.EndsWith(".doc", StringComparison.OrdinalIgnoreCase) ||
            unwrapped.EndsWith(".docx", StringComparison.OrdinalIgnoreCase) ||
            unwrapped.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ||
            unwrapped.EndsWith(".odt", StringComparison.OrdinalIgnoreCase) ||
            cleaned.Contains("\\205", StringComparison.Ordinal))
        {
            return null;
        }

        return cleaned;
    }

    public static string CleanDisplayTitle(string rawTitle, string? knownAuthor)
    {
        string trimmed = CollapseSpaces(rawTitle);
        if (string.IsNullOrWhiteSpace(trimmed)) return string.Empty;

        var m = LeadingParenthesizedAuthorRegex.Match(trimmed);
        if (m.Success)
        {
            string? parsedAuthor = CleanAuthorValue(m.Groups["author"].Value);
            string rest = m.Groups["rest"].Value.Trim();
            if (!string.IsNullOrWhiteSpace(rest) &&
                (!string.IsNullOrWhiteSpace(knownAuthor) || !string.IsNullOrWhiteSpace(parsedAuthor)))
            {
                return rest;
            }
        }

        return trimmed;
    }

    public static string? CleanAuthorValue(string? val)
    {
        string? cleaned = CleanMetadataValue(val);
        if (string.IsNullOrWhiteSpace(cleaned)) return null;
        if (BogusAuthorTokens.Contains(cleaned)) return null;
        if (cleaned.Length <= 1) return null;
        return cleaned;
    }

    private static string? TryInferAuthorFromFileName(string pdfPath)
    {
        string baseName = Path.GetFileNameWithoutExtension(pdfPath);
        if (string.IsNullOrWhiteSpace(baseName)) return null;
        var m = LeadingParenthesizedAuthorRegex.Match(baseName.Trim());
        if (m.Success)
        {
            return CleanAuthorValue(m.Groups["author"].Value);
        }
        return null;
    }

    private static string? TryInferAuthorFromTitleOrPath(string title, string pdfPath)
    {
        if (!string.IsNullOrWhiteSpace(title))
        {
            var m = LeadingParenthesizedAuthorRegex.Match(title.Trim());
            if (m.Success)
            {
                string? a = CleanAuthorValue(m.Groups["author"].Value);
                if (!string.IsNullOrWhiteSpace(a)) return a;
            }
        }
        return TryInferAuthorFromFileName(pdfPath);
    }

    private static string CollapseSpaces(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        string cleaned = StripInvalidXmlChars(text);
        return MultiWhitespaceRegex.Replace(cleaned, " ").Trim();
    }

    public static string StripInvalidXmlChars(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;

        // Fast path: en el 99.9% de los textos PDF no hay caracteres XML inválidos; evita asignar StringBuilder.
        bool needsCleaning = false;
        for (int i = 0; i < value.Length; i++)
        {
            char ch = value[i];
            if (char.IsHighSurrogate(ch))
            {
                if (i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                {
                    i++;
                    continue;
                }
                needsCleaning = true;
                break;
            }
            if (char.IsLowSurrogate(ch) ||
                !(ch == '\t' || ch == '\n' || ch == '\r' ||
                  (ch >= 0x20 && ch <= 0xD7FF) ||
                  (ch >= 0xE000 && ch <= 0xFFFD)))
            {
                needsCleaning = true;
                break;
            }
        }
        if (!needsCleaning) return value;

        var sb = new StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            char ch = value[i];
            if (char.IsHighSurrogate(ch))
            {
                if (i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                {
                    sb.Append(ch);
                    sb.Append(value[i + 1]);
                    i++;
                }
                continue;
            }
            if (char.IsLowSurrogate(ch))
                continue;

            if (ch == '\t' || ch == '\n' || ch == '\r' ||
                (ch >= 0x20 && ch <= 0xD7FF) ||
                (ch >= 0xE000 && ch <= 0xFFFD))
            {
                sb.Append(ch);
            }
        }
        return sb.ToString();
    }

    private static string XmlEscape(string? value)
        => WebUtility.HtmlEncode(StripInvalidXmlChars(value));

    public static string SanitizeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Libro";

        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(Math.Min(name.Length, 120));
        foreach (char c in name)
        {
            if (c < 0x20) continue;
            sb.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);
        }

        string clean = sb.ToString().Replace("..", "_", StringComparison.Ordinal).Trim().TrimEnd('.');
        if (clean.Length > 120)
            clean = clean[..120].Trim().TrimEnd('.');

        if (string.IsNullOrWhiteSpace(clean))
            return "Libro";

        if (IsWindowsReservedDeviceName(clean))
            return "_" + clean;

        return clean;
    }

    private static bool IsWindowsReservedDeviceName(string name)
    {
        string upper = name.ToUpperInvariant();
        return upper is "CON" or "PRN" or "AUX" or "NUL"
            or "COM1" or "COM2" or "COM3" or "COM4" or "COM5" or "COM6" or "COM7" or "COM8" or "COM9"
            or "LPT1" or "LPT2" or "LPT3" or "LPT4" or "LPT5" or "LPT6" or "LPT7" or "LPT8" or "LPT9";
    }

    private static string ResolveUniqueOutputPath(string dir, string baseName, string ext)
    {
        string candidate = Path.Combine(dir, baseName + ext);
        if (!File.Exists(candidate)) return candidate;

        for (int i = 1; i < 1000; i++)
        {
            candidate = Path.Combine(dir, $"{baseName} ({i}){ext}");
            if (!File.Exists(candidate)) return candidate;
        }
        return Path.Combine(dir, $"{baseName}_{Guid.NewGuid():N}{ext}");
    }

    private static double ComputeMedian(IEnumerable<double> values)
        => ComputePercentile(values, 0.5);

    private static double ComputePercentile(IEnumerable<double> values, double percentile)
    {
        var list = values.Where(v => !double.IsNaN(v) && !double.IsInfinity(v)).OrderBy(v => v).ToList();
        if (list.Count == 0) return 0;
        double pos = Math.Clamp(percentile, 0.0, 1.0) * (list.Count - 1);
        int lower = (int)Math.Floor(pos);
        int upper = (int)Math.Ceiling(pos);
        if (lower == upper) return list[lower];
        double weight = pos - lower;
        return list[lower] * (1 - weight) + list[upper] * weight;
    }
}
