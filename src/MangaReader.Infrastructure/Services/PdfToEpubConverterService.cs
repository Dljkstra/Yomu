using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using MangaReader.Domain.Interfaces;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;
using UglyToad.PdfPig.Outline;
using VersOne.Epub;

namespace MangaReader.Infrastructure.Services;

/// <summary>
/// Conversor 100% offline de libros PDF a EPUB 3 fluido.
/// Abre el PDF original estrictamente en modo solo lectura, deduplica glifos superpuestos,
/// filtra encabezados/folios en márgenes reales, fusiona títulos multilínea, jerarquiza
/// capítulos (h1) y subtítulos (h2), equilibra secciones largas y auto-valida el EPUB resultante.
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

    private static readonly Regex SpacedSingleLettersRegex = new(
        @"^(?:[\p{L}]\s+){2,}[\p{L}]\s*$",
        RegexOptions.Compiled);

    private static readonly Regex LeadingParenthesizedAuthorRegex = new(
        @"^\(\s*(?<author>[\p{L}][\p{L}\s.,'\-]{2,58})\s*\)\s*[-–—]\s*(?<rest>.+)$",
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

    private sealed record ExtractedLine(
        int PageNumber,
        string Text,
        double Left,
        double Right,
        double Bottom,
        double Top,
        double FontSize,
        double PageWidth,
        double PageHeight);

    private enum BlockKind
    {
        Paragraph,
        Subheading
    }

    private enum HeadingKind
    {
        None,
        Chapter,
        Subheading
    }

    private sealed record ContentBlock(BlockKind Kind, string Text);

    private sealed class ChapterDraft
    {
        public required string Title { get; set; }
        public List<ContentBlock> Blocks { get; } = new();

        public int ParagraphCount => Blocks.Count(b => b.Kind == BlockKind.Paragraph);
        public int TotalTextChars => Blocks.Sum(b => b.Text.Length);
    }

    public Task<PdfInspectionResult> InspectAsync(string pdfPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(pdfPath) || !File.Exists(pdfPath))
            throw new FileNotFoundException("El archivo PDF especificado no existe.", pdfPath);

        return Task.Run(() =>
        {
            using var fs = new FileStream(pdfPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var doc = PdfDocument.Open(fs);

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

            string? title = CleanTitleValue(doc.Information?.Title);
            string? author = CleanAuthorValue(doc.Information?.Author);
            if (string.IsNullOrWhiteSpace(author))
            {
                author = TryInferAuthorFromFileName(pdfPath);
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
        }, cancellationToken);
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

        var inspection = await InspectAsync(options.SourcePdfPath, cancellationToken);
        if (inspection.PageCount <= 0)
            throw new InvalidOperationException("El archivo PDF no contiene páginas válidas.");

        string bookTitle = !string.IsNullOrWhiteSpace(options.TitleOverride)
            ? options.TitleOverride!.Trim()
            : (!string.IsNullOrWhiteSpace(inspection.DetectedTitle)
                ? inspection.DetectedTitle!
                : Path.GetFileNameWithoutExtension(options.SourcePdfPath));

        string? bookAuthor = CleanAuthorValue(options.AuthorOverride)
            ?? inspection.DetectedAuthor
            ?? TryInferAuthorFromTitleOrPath(bookTitle, options.SourcePdfPath);

        bool useOcr = false;
        List<ChapterDraft> chapters;

        if (!inspection.HasSelectableText)
        {
            if (!options.UseOcrFallbackIfScanned || _pdfRenderer == null || _ocrExtractor == null || !_ocrExtractor.IsAvailable)
            {
                throw new InvalidOperationException(
                    "Este PDF está compuesto por imágenes escaneadas sin texto seleccionable y el modo OCR no fue activado o no está disponible.");
            }

            useOcr = true;
            chapters = await ExtractChaptersWithOcrAsync(options.SourcePdfPath, inspection.PageCount, bookTitle, progress, cancellationToken);
        }
        else
        {
            chapters = await Task.Run(
                () => ExtractChaptersFromTextPdf(options.SourcePdfPath, bookTitle, progress, cancellationToken),
                cancellationToken);
        }

        chapters = chapters.Where(c => c.Blocks.Count > 0).ToList();
        if (chapters.Count == 0)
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
                WriteEpubArchive(tempPath, bookTitle, bookAuthor, options.Language, chapters, coverData);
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
                ChapterCount = chapters.Count,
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

    private static List<ChapterDraft> ExtractChaptersFromTextPdf(
        string pdfPath,
        string bookTitle,
        IProgress<PdfConversionProgress>? progress,
        CancellationToken ct)
    {
        using var fs = new FileStream(pdfPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var doc = PdfDocument.Open(fs);

        int totalPages = doc.NumberOfPages;
        var allPagesLines = new List<List<ExtractedLine>>(totalPages);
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
        }

        var filteredLines = FilterHeadersAndFooters(allPagesLines);
        if (filteredLines.Count == 0) return new List<ChapterDraft>();

        double bodyFontSize = ComputeMedian(filteredLines.Select(l => l.FontSize));
        if (bodyFontSize <= 0) bodyFontSize = 11.0;

        // Pre-fusión de títulos y subtítulos que ocupan 2 a 4 líneas consecutivas
        var coalescedLines = CoalesceMultiLineHeadings(filteredLines, bodyFontSize);
        if (coalescedLines.Count == 0) return new List<ChapterDraft>();

        double leftMargin = ComputePercentile(coalescedLines.Select(l => l.Left), 0.15);
        double rightMargin = ComputePercentile(coalescedLines.Select(l => l.Right), 0.85);

        var samePageGaps = new List<double>();
        for (int i = 1; i < coalescedLines.Count; i++)
        {
            if (coalescedLines[i].PageNumber == coalescedLines[i - 1].PageNumber)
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
        var currentPara = new StringBuilder();
        ExtractedLine? prevBodyLine = null;
        int lastBookmarkPageApplied = -1;
        bool inTocSection = false;
        bool inBibliographySection = false;
        int tocStartPage = -1;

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
            if (currentPara.Length == 0) return;
            string pText = CollapseSpaces(currentPara.ToString());
            currentPara.Clear();
            if (string.IsNullOrWhiteSpace(pText)) return;

            EnsureCurrentChapter();
            currentChapter!.Blocks.Add(new ContentBlock(BlockKind.Paragraph, pText));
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
                // Nunca sobrescribir destructivamente un título previo real (p. ej. en portada/portadilla);
                // conservar el título anterior como subtítulo si no era el marcador genérico "Inicio".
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

        for (int i = 0; i < coalescedLines.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var line = coalescedLines[i];
            ExtractedLine? prevLine = i > 0 ? coalescedLines[i - 1] : null;
            ExtractedLine? nextLine = i + 1 < coalescedLines.Count ? coalescedLines[i + 1] : null;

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
                     currentPara.Length == 0 &&
                     MatchesBookmarkHeaderLine(line.Text, currentChapter.Title))
            {
                // Si la línea 1 era el número del capítulo ("1") y la línea 2 era el título ("¿Qué es huna?"),
                // evitar duplicar el título del marcador dentro del cuerpo del capítulo.
                continue;
            }

            // 2. Manejo especial dentro de SUMARIO / ÍNDICE para no cortar entradas con puntos guía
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
                    if (currentPara.Length > 0)
                    {
                        AppendLineWithDehyphenation(currentPara, line.Text);
                    }
                    else
                    {
                        currentPara.Append(line.Text);
                    }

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

                // Si cambiamos de página o aparece un encabezado real fuera de entradas del índice, salimos del modo TOC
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
                    currentPara.Append(line.Text);
                    FlushParagraph();
                    prevBodyLine = null;
                    continue;
                }
            }

            // 3. Detección jerárquica de capítulos (h1) y subtítulos (h2)
            if (!hasExplicitBookmarks)
            {
                var headingKind = ClassifyHeading(line, prevLine, nextLine, bodyFontSize, medianGap, bookTitle);
                if (headingKind == HeadingKind.Chapter)
                {
                    // En la portadilla (página 1), evitar partir cada línea grande en capítulos distintos;
                    // y si dentro del capítulo N reaparece una figura/encabezado con el mismo número "N.", tratarlo como subtítulo interno.
                    if ((line.PageNumber == 1 && currentChapter != null && chapters.Count == 1 && currentChapter.ParagraphCount == 0 && currentPara.Length == 0) ||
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
                // Incluso con marcadores PDF, reconocer subsecciones internas (p. ej. 3.2.2. ...) como <h2>
                if (ClassifyHeading(line, prevLine, nextLine, bodyFontSize, medianGap, bookTitle) == HeadingKind.Subheading)
                {
                    AddSubheading(line.Text);
                    continue;
                }
            }

            // 4. Reconstrucción de párrafos fluidos (incluyendo continuación limpia entre páginas)
            if (currentPara.Length == 0)
            {
                currentPara.Append(line.Text);
                prevBodyLine = line;
                continue;
            }

            bool startNewPara = ShouldStartNewParagraph(prevBodyLine!, line, bodyFontSize, medianGap, leftMargin, rightMargin);
            if (startNewPara)
            {
                FlushParagraph();
                currentPara.Append(line.Text);
            }
            else
            {
                AppendLineWithDehyphenation(currentPara, line.Text);
            }

            prevBodyLine = line;
        }

        FlushParagraph();

        return BalanceAndCleanChapters(chapters, bookTitle);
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
                    left,
                    right,
                    bottom,
                    top,
                    first.FontSize,
                    first.PageWidth,
                    first.PageHeight));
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
        if (next.PageNumber != first.PageNumber) return false;

        string nextText = next.Text.Trim();
        if (nextText.Length < 2 || nextText.Length > 90) return false;
        if (currentLength + 1 + nextText.Length > 175) return false;
        if (TocEntryLineRegex.IsMatch(nextText)) return false;
        if (SpacedSingleLettersRegex.IsMatch(nextText)) return false;

        // Misma jerarquía tipográfica
        double fontTolerance = Math.Max(1.8, first.FontSize * 0.14);
        if (Math.Abs(next.FontSize - first.FontSize) > fontTolerance)
            return false;

        // Proximidad vertical razonable dentro del mismo bloque de título
        double vGap = prev.Bottom - next.Top;
        if (vGap > first.FontSize * 2.2 || vGap < -first.FontSize * 0.6)
            return false;

        // No absorber un nuevo capítulo/subsección independiente ni diálogo/viñeta
        if (StartsDistinctHeadingOrList(nextText))
            return false;

        bool firstAllCaps = CountLetters(first.Text) >= 3 && IsMostlyUppercase(first.Text, 0.82);
        bool nextAllCaps = CountLetters(nextText) >= 2 && IsMostlyUppercase(nextText, 0.82);

        // Si el encabezado tiene tamaño de cuerpo (solo distinguible por mayúsculas/numeración), exigir mayúsculas en ambos
        if (first.FontSize < bodyFontSize * 1.15)
        {
            if (!firstAllCaps || !nextAllCaps)
                return false;
        }
        else
        {
            // Incluso en fuente grande, si la primera línea era todo mayúsculas y la siguiente pasa a párrafo normal en minúsculas, no mezclar
            if (firstAllCaps && !nextAllCaps && nextText.Length > 45)
                return false;
        }

        // Si la línea previa ya cerró con punto o signo de cierre y la siguiente empieza como oración normal larga, no unir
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
        var m = Regex.Match(text.Trim(), @"^(?<n>\d{1,2})(?!\.\d)[.)]\s+");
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

        if (text.Equals(bookTitle, StringComparison.OrdinalIgnoreCase) && line.PageNumber > 2)
            return HeadingKind.None;

        char last = text[^1];
        if (last is ',' or ';')
            return HeadingKind.None;

        // 1. Subsecciones multinivel (ej. "3.2.2. EL UHANE O YO MEDIO.") -> Subheading (h2)
        if (MultiLevelSubheadingRegex.IsMatch(text) && text.Length <= 135)
        {
            if (IsMostlyUppercase(text, 0.72) || line.FontSize >= bodyFontSize * 1.08 || text.Length <= 90)
                return HeadingKind.Subheading;
        }

        // 2. Palabras clave explícitas de capítulo (Capítulo, Prólogo, Sumario, Bibliografía, Conclusión...)
        if (ChapterHeadingRegex.IsMatch(text))
            return HeadingKind.Chapter;

        // 3. Numeral romano aislado en tamaño destacado
        if (StandaloneRomanHeadingRegex.IsMatch(text) && line.FontSize >= bodyFontSize * 1.18)
            return HeadingKind.Chapter;

        // 4. Capítulo numerado de primer nivel (ej. "1. ¿QUÉ ES “HUNA”?", "4. ¿CÓMO PONER EN PRÁCTICA EL HUNA?")
        if (TopLevelNumberedHeadingRegex.IsMatch(text) && text.Length <= 145)
        {
            if (line.FontSize >= bodyFontSize * 1.14 || IsMostlyUppercase(text, 0.75))
                return HeadingKind.Chapter;
        }

        // 5. Fuente claramente mayor al cuerpo -> Capítulo principal
        if (line.FontSize >= bodyFontSize * 1.25 && text.Length <= 150)
            return HeadingKind.Chapter;

        // 6. Fuente moderadamente mayor al cuerpo -> Subtítulo interno (h2)
        if (line.FontSize >= bodyFontSize * 1.13 && text.Length <= 120)
            return HeadingKind.Subheading;

        // 7. Subtítulo en mayúsculas sostenidas separado visualmente del párrafo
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

        // 1. Limpiar stubs vacíos o portadillas residuales diminutas (p. ej. "F E E U")
        var cleaned = new List<ChapterDraft>(rawChapters.Count);
        for (int i = 0; i < rawChapters.Count; i++)
        {
            var ch = rawChapters[i];

            if (ch.Blocks.Count == 0)
            {
                if (i + 1 < rawChapters.Count && !string.Equals(ch.Title, "Inicio", StringComparison.OrdinalIgnoreCase))
                {
                    rawChapters[i + 1].Blocks.Insert(0, new ContentBlock(BlockKind.Subheading, ch.Title));
                }
                continue;
            }

            // Si el primer "capítulo" es solo ruido de portadilla (< 30 caracteres de párrafo, ej. siglas editoriales),
            // omitir ese fragmento huérfano cuando ya existen capítulos reales detrás.
            int paraChars = ch.Blocks.Where(b => b.Kind == BlockKind.Paragraph).Sum(b => b.Text.Length);
            if (i == 0 && rawChapters.Count > 1 && ch.ParagraphCount <= 1 && paraChars < 30 &&
                !TocSectionTitleRegex.IsMatch(ch.Title))
            {
                continue;
            }

            cleaned.Add(ch);
        }

        if (cleaned.Count == 0)
            cleaned.AddRange(rawChapters.Where(c => c.Blocks.Count > 0));

        // 2. Subdividir solo capítulos verdaderamente masivos (>140 bloques) en fronteras de primer nivel (ej. 3.2., 3.3.) o partes equilibradas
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
            }
            else if (ch.ParagraphCount > 140)
            {
                balanced.AddRange(SplitLongPlainChapter(ch, string.Equals(ch.Title, "Inicio", StringComparison.OrdinalIgnoreCase) ? bookTitle : ch.Title, 65));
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
        ChapterDraft current = new() { Title = $"{baseTitle} — Parte {sectionIdx}" };
        result.Add(current);

        foreach (var block in source.Blocks)
        {
            if (current.ParagraphCount >= targetParagraphsPerSection && block.Kind == BlockKind.Paragraph)
            {
                sectionIdx++;
                current = new ChapterDraft { Title = $"{baseTitle} — Parte {sectionIdx}" };
                result.Add(current);
            }
            current.Blocks.Add(block);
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

        // Continuación entre páginas: si la última línea de la página anterior NO cerró oración,
        // unir fluidamente la oración a través del salto de página.
        if (curr.PageNumber != prev.PageNumber)
        {
            if (!prevEndsSentence)
                return false;

            bool crossPageIndent = curr.Left > leftMargin + bodyFontSize * 0.85;
            bool crossPageShortPrev = rightMargin > leftMargin + bodyFontSize * 5 &&
                                      prev.Right < rightMargin - bodyFontSize * 2.6;
            return crossPageIndent || crossPageShortPrev;
        }

        // En la misma página: si la línea anterior no terminó oración y la siguiente sigue en minúscula
        // dentro de un interlineado razonable, mantener la misma oración unida.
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

            // Guion de división silábica al final de línea (no raya de diálogo '—')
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

            for (int i = 0; i < orderedWords.Count; i++)
            {
                string wordText = SanitizeDuplicateInitialCaps(orderedWords[i].Text);
                if (i > 0)
                {
                    double hGap = orderedWords[i].BoundingBox.Left - orderedWords[i - 1].BoundingBox.Right;
                    bool kerningSplit = hGap <= Math.Max(0.75, fontSize * 0.085) &&
                                        EndsWithLetter(orderedWords[i - 1].Text) &&
                                        StartsWithLowerLetter(wordText);
                    if (!kerningSplit)
                        sb.Append(' ');
                }
                sb.Append(wordText);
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
                left,
                right,
                bottom,
                top,
                fontSize,
                page.Width,
                page.Height));
        }

        return result;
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
                    // Reemplazar por el último glifo dibujado (en traducciones/correcciones PDF suele ser el definitivo)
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

        // Corrige capitulares duplicadas tipo "ÉElla" o "EElla" cuando comparten la misma letra base seguida de minúsculas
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

        // Formatos explícitos ("Pág. 12", "- 12 -", "12 / 140") son siempre folios
        if (ExplicitPagePrefixFolioRegex.IsMatch(trimmed) || DecoratedDigitsFolioRegex.IsMatch(trimmed))
            return true;

        // En el borde inferior de la página cualquier folio numérico o romano aislado es numeración de página
        if (isBottom)
            return true;

        // En el borde superior: distinguir folio de página (ej. "17" en pág. 17) de un título de capítulo "1" o "I" en fuente grande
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
        List<ChapterDraft> chapters,
        (byte[] Bytes, string Ext, string Mime)? coverData)
    {
        string bookUuid = $"urn:uuid:{Guid.NewGuid():D}";
        string lang = string.IsNullOrWhiteSpace(language) ? "es" : language.Trim();
        string? cleanCreator = CleanAuthorValue(author);
        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        using var fs = new FileStream(outputEpubPath, FileMode.Create, FileAccess.Write, FileShare.None);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);

        // 1. Entrada mimetype obligatoria sin comprimir y en primer lugar
        var mimeEntry = zip.CreateEntry("mimetype", CompressionLevel.NoCompression);
        using (var w = new StreamWriter(mimeEntry.Open(), utf8NoBom))
        {
            w.Write("application/epub+zip");
        }

        // 2. META-INF/container.xml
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

        // 3. Hoja de estilos limpia y adaptable a temas Claro/Oscuro/Sepia
        var cssEntry = zip.CreateEntry("OEBPS/styles.css", CompressionLevel.Optimal);
        using (var w = new StreamWriter(cssEntry.Open(), utf8NoBom))
        {
            w.Write("""
                body { line-height: 1.65; margin: 1.2em; text-align: justify; }
                h1 { font-size: 1.45em; margin: 0.8em 0 1em 0; text-align: left; line-height: 1.3; }
                h2 { font-size: 1.16em; margin: 1.35em 0 0.55em 0; text-align: left; line-height: 1.35; font-weight: 600; }
                p { margin: 0 0 0.85em 0; text-indent: 0; }
                """);
        }

        // 4. Portada opcional
        string? coverHref = null;
        if (coverData.HasValue)
        {
            coverHref = $"images/cover{coverData.Value.Ext}";
            var coverEntry = zip.CreateEntry($"OEBPS/{coverHref}", CompressionLevel.Optimal);
            using var cs = coverEntry.Open();
            cs.Write(coverData.Value.Bytes, 0, coverData.Value.Bytes.Length);
        }

        // 5. Capítulos XHTML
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
            foreach (var block in ch.Blocks)
            {
                if (block.Kind == BlockKind.Subheading)
                {
                    w.WriteLine($"  <h2>{XmlEscape(block.Text)}</h2>");
                }
                else
                {
                    w.WriteLine($"  <p>{XmlEscape(block.Text)}</p>");
                }
            }
            w.WriteLine("</body>");
            w.WriteLine("</html>");
        }

        // 6. OEBPS/nav.xhtml (EPUB 3 Navigation Document)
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

        // 7. OEBPS/toc.ncx (compatibilidad universal EPUB 2/3)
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

        // 8. OEBPS/content.opf (EPUB 3 Package Document)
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
        return Regex.Replace(cleaned, @"\s+", " ").Trim();
    }

    public static string StripInvalidXmlChars(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;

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

            // XML 1.0 permite únicamente: #x9 | #xA | #xD | [#x20-#xD7FF] | [#xE000-#xFFFD]
            if (ch == '\t' || ch == '\n' || ch == '\r' ||
                (ch >= 0x20 && ch <= 0xD7FF) ||
                (ch >= 0xE000 && ch <= 0xFFFD))
            {
                sb.Append(ch);
            }
        }
        return sb.ToString();
    }

    private static bool MatchesBookmarkHeaderLine(string lineText, string bookmarkTitle)
    {
        string lineSig = NormalizeHeaderSignature(lineText);
        string bmSig = NormalizeHeaderSignature(bookmarkTitle);
        if (lineSig.Length > 0 && string.Equals(lineSig, bmSig, StringComparison.OrdinalIgnoreCase))
            return true;

        // Caso típico: marcador "1. ¿Qué es huna?" y primera línea de página "1" (o "1.")
        if (PureFolioRegex.IsMatch(lineText.Trim()) &&
            TryExtractLeadingTopNumber(bookmarkTitle, out int bmNum) &&
            int.TryParse(lineText.Trim().Trim('.', '-', '–', '—', ' '), out int lineNum) &&
            bmNum == lineNum)
        {
            return true;
        }

        // Caso típico: marcador "1. ¿Qué es huna?" y segunda línea de página "¿Qué es huna?"
        if (lineSig.Length >= 4 && bmSig.Length > lineSig.Length && bmSig.EndsWith(lineSig, StringComparison.OrdinalIgnoreCase))
            return true;

        return false;
    }

    private static string XmlEscape(string? value)
        => WebUtility.HtmlEncode(StripInvalidXmlChars(value));

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (char c in name)
        {
            sb.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);
        }
        return sb.ToString().Trim().TrimEnd('.');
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
