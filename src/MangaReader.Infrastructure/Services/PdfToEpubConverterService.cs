using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using MangaReader.Domain.Interfaces;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Outline;
using VersOne.Epub;

namespace MangaReader.Infrastructure.Services;

/// <summary>
/// Conversor 100% offline de libros PDF a EPUB 3 fluido.
/// Abre el PDF original estrictamente en modo solo lectura, reconstruye párrafos,
/// filtra encabezados/folios, detecta capítulos y auto-valida el EPUB resultante.
/// </summary>
public sealed class PdfToEpubConverterService : IPdfToEpubConverter
{
    private readonly IPdfRendererService? _pdfRenderer;
    private readonly IPageTextExtractor? _ocrExtractor;

    private static readonly Regex PureFolioRegex = new(
        @"^\s*[-–—·|]?\s*(?:p[áa]g\.?|p[áa]gina|page)?\s*(?:\d{1,5}|[ivxlcdm]{1,7})\s*(?:de\s+\d{1,5}|/\s*\d{1,5})?\s*[-–—·|]?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ChapterHeadingRegex = new(
        @"^(?:(?:cap[íi]tulo|chapter|parte|part|libro|book|acto|act|secci[óo]n|section)\s+(?:\d+|[ivxlcdm]+|[a-záéíóúñ]+)|pr[óo]logo|prologue|ep[íi]logo|epilogue|introducci[óo]n|introduction|prefacio|preface|[ivxlcdm]{1,6}\.?)(?:\s*[:.\-–—]\s*.+)?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex DigitsStripRegex = new(@"\d+", RegexOptions.Compiled);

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

    private sealed class ChapterDraft
    {
        public required string Title { get; set; }
        public List<string> Paragraphs { get; } = new();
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

            string? title = CleanMetadataValue(doc.Information?.Title);
            string? author = CleanMetadataValue(doc.Information?.Author);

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

        string? bookAuthor = !string.IsNullOrWhiteSpace(options.AuthorOverride)
            ? options.AuthorOverride!.Trim()
            : inspection.DetectedAuthor;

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

        chapters = chapters.Where(c => c.Paragraphs.Count > 0).ToList();
        if (chapters.Count == 0)
        {
            throw new InvalidOperationException("No se pudo extraer contenido de texto legible del PDF.");
        }

        // Preparar bytes de portada opcional (sin fallar si no hay portada disponible)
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

            if (current == null || (i > 0 && i % pagesPerSection == 0 && current.Paragraphs.Count >= 10))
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
                    current.Paragraphs.Add(cleaned);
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

        double leftMargin = ComputePercentile(filteredLines.Select(l => l.Left), 0.15);
        double rightMargin = ComputePercentile(filteredLines.Select(l => l.Right), 0.85);

        var samePageGaps = new List<double>();
        for (int i = 1; i < filteredLines.Count; i++)
        {
            if (filteredLines[i].PageNumber == filteredLines[i - 1].PageNumber)
            {
                double gap = filteredLines[i - 1].Bottom - filteredLines[i].Top;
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

        void FlushParagraph()
        {
            if (currentPara.Length == 0) return;
            string pText = CollapseSpaces(currentPara.ToString());
            currentPara.Clear();
            if (string.IsNullOrWhiteSpace(pText)) return;

            if (currentChapter == null)
            {
                currentChapter = new ChapterDraft { Title = chapters.Count == 0 ? "Inicio" : $"Capítulo {chapters.Count + 1}" };
                chapters.Add(currentChapter);
            }
            currentChapter.Paragraphs.Add(pText);
        }

        void StartNewChapter(string title)
        {
            FlushParagraph();
            string cleanTitle = CollapseSpaces(title);
            if (string.IsNullOrWhiteSpace(cleanTitle))
                cleanTitle = $"Capítulo {chapters.Count + 1}";

            if (currentChapter != null && currentChapter.Paragraphs.Count == 0)
            {
                currentChapter.Title = cleanTitle;
            }
            else
            {
                currentChapter = new ChapterDraft { Title = cleanTitle };
                chapters.Add(currentChapter);
            }
            prevBodyLine = null;
        }

        foreach (var line in filteredLines)
        {
            ct.ThrowIfCancellationRequested();

            // 1. Corte por marcador nativo del PDF al entrar a la página correspondiente
            if (hasExplicitBookmarks &&
                line.PageNumber != lastBookmarkPageApplied &&
                bookmarkTitlesByPage.TryGetValue(line.PageNumber, out string? bmTitle))
            {
                lastBookmarkPageApplied = line.PageNumber;
                StartNewChapter(bmTitle);

                // Si la primera línea de la página repite exactamente el título del marcador, no duplicarla en el cuerpo
                if (string.Equals(NormalizeHeaderSignature(line.Text), NormalizeHeaderSignature(bmTitle), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
            }

            // 2. Detección heurística de título de capítulo cuando no hay marcadores en esa página
            if (!hasExplicitBookmarks && IsLikelyChapterHeading(line, bodyFontSize, bookTitle))
            {
                StartNewChapter(line.Text);
                continue;
            }

            // 3. Reconstrucción de párrafos fluidos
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

        // Si un libro largo no tenía ni marcadores ni encabezados detectables, subdividir en secciones cómodas
        if (chapters.Count == 1 && chapters[0].Paragraphs.Count > 120)
        {
            chapters = SplitLongSingleChapter(chapters[0], bookTitle, targetParagraphsPerSection: 70);
        }
        else if (chapters.Count == 1 && chapters[0].Title == "Inicio")
        {
            chapters[0].Title = bookTitle;
        }

        return chapters;
    }

    private static List<ChapterDraft> SplitLongSingleChapter(ChapterDraft source, string bookTitle, int targetParagraphsPerSection)
    {
        var result = new List<ChapterDraft>();
        int sectionIdx = 1;
        ChapterDraft current = new() { Title = $"{bookTitle} — Parte {sectionIdx}" };
        result.Add(current);

        foreach (string p in source.Paragraphs)
        {
            if (current.Paragraphs.Count >= targetParagraphsPerSection)
            {
                sectionIdx++;
                current = new ChapterDraft { Title = $"{bookTitle} — Parte {sectionIdx}" };
                result.Add(current);
            }
            current.Paragraphs.Add(p);
        }

        return result;
    }

    private static bool IsLikelyChapterHeading(ExtractedLine line, double bodyFontSize, string bookTitle)
    {
        string text = line.Text.Trim();
        if (text.Length < 2 || text.Length > 90) return false;

        // Evitar confundir el título del libro repetido como capítulo tras capítulo
        if (text.Equals(bookTitle, StringComparison.OrdinalIgnoreCase) && line.PageNumber > 2)
            return false;

        if (ChapterHeadingRegex.IsMatch(text))
            return true;

        bool significantlyLarger = line.FontSize >= bodyFontSize * 1.28;
        if (significantlyLarger)
        {
            char last = text[^1];
            // Un encabezado real rara vez termina en coma o punto y coma
            if (last != ',' && last != ';')
                return true;
        }

        return false;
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

        if (curr.PageNumber == prev.PageNumber)
        {
            double gap = prev.Bottom - curr.Top;
            double threshold = Math.Max(medianGap * 1.65, medianGap + bodyFontSize * 0.45);
            if (gap > threshold)
                return true;
        }

        string prevTrim = prev.Text.TrimEnd();
        bool prevEndsSentence = prevTrim.Length > 0 && IsSentenceTerminator(prevTrim[^1]);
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
        var words = page.GetWords().Where(w => !string.IsNullOrWhiteSpace(w.Text)).ToList();
        if (words.Count == 0) return new List<ExtractedLine>();

        double medianWordHeight = ComputeMedian(words.Select(w => Math.Max(1.0, w.BoundingBox.Height)));
        double lineTolerance = Math.Max(2.0, medianWordHeight * 0.48);

        // Ordenar de arriba hacia abajo (Y decreciente en coordenadas PDF)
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
            var sb = new StringBuilder();
            for (int i = 0; i < orderedWords.Count; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(orderedWords[i].Text);
            }

            string text = CollapseSpaces(sb.ToString());
            if (string.IsNullOrWhiteSpace(text)) continue;

            double left = orderedWords.Min(w => w.BoundingBox.Left);
            double right = orderedWords.Max(w => w.BoundingBox.Right);
            double bottom = orderedWords.Min(w => w.BoundingBox.Bottom);
            double top = orderedWords.Max(w => w.BoundingBox.Top);
            double fontSize = ComputeMedian(orderedWords.Select(EstimateWordFontSize));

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
        var topFreq = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var bottomFreq = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        if (totalPages >= 3)
        {
            foreach (var pLines in pagesLines)
            {
                var seenTop = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var seenBottom = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var l in pLines)
                {
                    if (l.PageHeight <= 0) continue;
                    bool inTopZone = l.Bottom >= l.PageHeight * 0.90;
                    bool inBottomZone = l.Top <= l.PageHeight * 0.10;

                    if (inTopZone)
                    {
                        string sig = NormalizeHeaderSignature(l.Text);
                        if (sig.Length > 0 && seenTop.Add(sig))
                            topFreq[sig] = topFreq.GetValueOrDefault(sig) + 1;
                    }
                    else if (inBottomZone)
                    {
                        string sig = NormalizeHeaderSignature(l.Text);
                        if (sig.Length > 0 && seenBottom.Add(sig))
                            bottomFreq[sig] = bottomFreq.GetValueOrDefault(sig) + 1;
                    }
                }
            }
        }

        int repeatThreshold = Math.Max(3, (int)Math.Ceiling(totalPages * 0.35));
        var output = new List<ExtractedLine>();

        foreach (var pLines in pagesLines)
        {
            foreach (var l in pLines)
            {
                bool inTopZone = l.PageHeight > 0 && l.Bottom >= l.PageHeight * 0.90;
                bool inBottomZone = l.PageHeight > 0 && l.Top <= l.PageHeight * 0.10;

                if (inTopZone || inBottomZone)
                {
                    if (PureFolioRegex.IsMatch(l.Text))
                        continue;

                    if (totalPages >= 3 && l.Text.Length <= 100)
                    {
                        string sig = NormalizeHeaderSignature(l.Text);
                        if (sig.Length > 0)
                        {
                            if (inTopZone && topFreq.GetValueOrDefault(sig) >= repeatThreshold)
                                continue;
                            if (inBottomZone && bottomFreq.GetValueOrDefault(sig) >= repeatThreshold)
                                continue;
                        }
                    }
                }

                output.Add(l);
            }
        }

        return output;
    }

    private static string NormalizeHeaderSignature(string text)
    {
        string noDigits = DigitsStripRegex.Replace(text, "");
        return CollapseSpaces(noDigits).Trim(' ', '-', '–', '—', '·', '|', '.').ToLowerInvariant();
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
        string creator = string.IsNullOrWhiteSpace(author) ? "Desconocido" : author.Trim();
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
            foreach (string para in ch.Paragraphs)
            {
                w.WriteLine($"  <p>{XmlEscape(para)}</p>");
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
            w.WriteLine($"    <dc:creator>{XmlEscape(creator)}</dc:creator>");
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

    private static string CollapseSpaces(string text)
        => Regex.Replace(text ?? string.Empty, @"\s+", " ").Trim();

    private static string XmlEscape(string? value)
        => WebUtility.HtmlEncode(value ?? string.Empty);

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
