using System.Security.Cryptography;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using MangaReader.Engines;
using MangaReader.Infrastructure.Services;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace MangaReader.Tests;

public sealed class PdfToEpubConverterTests : IDisposable
{
    private readonly string _tempDir;

    public PdfToEpubConverterTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"yomu_pdf2epub_tests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    private string CreateNarrativePdf()
    {
        var builder = new PdfDocumentBuilder();
        builder.DocumentInformation.Title = "Cronicas del Horizonte";
        builder.DocumentInformation.Author = "Autor de Prueba";

        string arialPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf");
        string arialBoldPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arialbd.ttf");
        bool hasTrueType = File.Exists(arialPath) && File.Exists(arialBoldPath);

        var bodyFont = hasTrueType
            ? builder.AddTrueTypeFont(File.ReadAllBytes(arialPath))
            : builder.AddStandard14Font(Standard14Font.Helvetica);
        var headingFont = hasTrueType
            ? builder.AddTrueTypeFont(File.ReadAllBytes(arialBoldPath))
            : builder.AddStandard14Font(Standard14Font.HelveticaBold);

        string ch1Title = hasTrueType ? "Capítulo 1: El Despertar" : "Capitulo 1: El Despertar";
        string ch2Title = hasTrueType ? "Capítulo 2: La Frontera" : "Capitulo 2: La Frontera";

        for (int p = 1; p <= 4; p++)
        {
            var page = builder.AddPage(PageSize.A4); // ~595 x 842
            // Encabezado repetido en franja superior (>90% de 842 = >758)
            page.AddText("CRONICAS DEL HORIZONTE - EDICION ESPECIAL", 9, new PdfPoint(72, 805), bodyFont);
            // Folio numérico en franja inferior (<10% de 842 = <84)
            page.AddText($"- {p} -", 9, new PdfPoint(285, 35), bodyFont);

            if (p == 1)
            {
                page.AddText(ch1Title, 20, new PdfPoint(72, 700), headingFont);
                page.AddText("Aquella manana el viento soplaba de forma extraordinaria-", 11, new PdfPoint(72, 650), bodyFont);
                page.AddText("mente clara sobre las colinas del valle antiguo.", 11, new PdfPoint(72, 634), bodyFont);

                page.AddText("Un segundo parrafo independiente comienza despues de un salto.", 11, new PdfPoint(72, 590), bodyFont);
            }
            else if (p == 2)
            {
                page.AddText("El protagonista continuo caminando sin mirar atras mientras", 11, new PdfPoint(72, 700), bodyFont);
                page.AddText("el sol iluminaba los senderos cubiertos de rocio fresco.", 11, new PdfPoint(72, 684), bodyFont);
            }
            else if (p == 3)
            {
                page.AddText(ch2Title, 20, new PdfPoint(72, 700), headingFont);
                page.AddText(hasTrueType ? "—Hemos llegado por fin —anunció el guía con serenidad." : "- Hemos llegado por fin - anuncio el guia con serenidad.", 11, new PdfPoint(72, 650), bodyFont);
                page.AddText("Todos guardaron silencio ante la inmensidad del paisaje.", 11, new PdfPoint(72, 634), bodyFont);
            }
            else
            {
                page.AddText("Asi concluyo la primera etapa de aquella travesia inolvidable.", 11, new PdfPoint(72, 700), bodyFont);
            }
        }

        string path = Path.Combine(_tempDir, "novela_prueba.pdf");
        File.WriteAllBytes(path, builder.Build());
        return path;
    }

    private string CreateBlankScannedPdf(int pages = 3)
    {
        var builder = new PdfDocumentBuilder();
        for (int i = 0; i < pages; i++)
        {
            var page = builder.AddPage(PageSize.A4);
            page.DrawRectangle(new PdfPoint(50, 50), 400, 600);
        }
        string path = Path.Combine(_tempDir, "escaneado_sin_texto.pdf");
        File.WriteAllBytes(path, builder.Build());
        return path;
    }

    [Fact]
    public async Task ConvertAsync_NarrativePdf_ReconstructsChaptersStripsNoiseDehyphenatesAndPreservesOriginalPdf()
    {
        string pdfPath = CreateNarrativePdf();
        byte[] hashBefore = SHA256.HashData(await File.ReadAllBytesAsync(pdfPath));

        var converter = new PdfToEpubConverterService();
        var inspection = await converter.InspectAsync(pdfPath);

        Assert.Equal(4, inspection.PageCount);
        Assert.True(inspection.HasSelectableText);
        Assert.False(inspection.IsComplexLayout);

        string outDir = Path.Combine(_tempDir, "out");
        var result = await converter.ConvertAsync(new PdfConversionOptions
        {
            SourcePdfPath = pdfPath,
            OutputDirectory = outDir,
            Language = "es"
        });

        Assert.True(File.Exists(result.OutputEpubPath));
        Assert.Equal(2, result.ChapterCount);
        Assert.False(result.UsedOcr);

        // Garantía anti-daño: el PDF original sigue idéntico bit por bit
        byte[] hashAfter = SHA256.HashData(await File.ReadAllBytesAsync(pdfPath));
        Assert.Equal(hashBefore, hashAfter);

        // Validar lectura real con EpubReaderEngine de Yomu
        using var engine = new EpubReaderEngine();
        bool loaded = await engine.LoadAsync(result.OutputEpubPath);
        Assert.True(loaded);

        var spine = engine.Spine;
        Assert.Equal(2, spine.Count);
        Assert.Contains("Capítulo 1", spine[0].Title);
        Assert.Contains("Capítulo 2", spine[1].Title);

        string ch1Html = await engine.RenderChapterHtmlAsync(spine[0].Id, EpubTheme.Dark, 18, "Georgia", 1.6, 40);
        Assert.Contains("extraordinariamente clara", ch1Html);
        Assert.DoesNotContain("EDICION ESPECIAL", ch1Html);
        Assert.DoesNotContain("- 1 -", ch1Html);

        string ch2Html = await engine.RenderChapterHtmlAsync(spine[1].Id, EpubTheme.Dark, 18, "Georgia", 1.6, 40);
        Assert.Contains("Hemos llegado por fin", ch2Html);
        Assert.DoesNotContain("- 3 -", ch2Html);
    }

    [Fact]
    public async Task InspectAsync_ScannedPdfWithoutText_ReportsNoSelectableText()
    {
        string pdfPath = CreateBlankScannedPdf(3);
        var converter = new PdfToEpubConverterService();

        var inspection = await converter.InspectAsync(pdfPath);

        Assert.Equal(3, inspection.PageCount);
        Assert.False(inspection.HasSelectableText);
    }

    [Fact]
    public async Task ConvertAsync_ScannedPdfWithOcrEnabled_ProducesReadableEpubViaOcrFallback()
    {
        string pdfPath = CreateBlankScannedPdf(2);
        var converter = new PdfToEpubConverterService(new FakePdfRenderer(), new FakeOcrExtractor());

        var result = await converter.ConvertAsync(new PdfConversionOptions
        {
            SourcePdfPath = pdfPath,
            OutputDirectory = Path.Combine(_tempDir, "ocr_out"),
            TitleOverride = "Libro Escaneado OCR",
            UseOcrFallbackIfScanned = true
        });

        Assert.True(result.UsedOcr);
        Assert.True(File.Exists(result.OutputEpubPath));

        using var engine = new EpubReaderEngine();
        Assert.True(await engine.LoadAsync(result.OutputEpubPath));
        var spine = engine.Spine;
        Assert.NotEmpty(spine);
        string html = await engine.RenderChapterHtmlAsync(spine[0].Id, EpubTheme.Light, 16, "Segoe UI", 1.5, 32);
        Assert.Contains("Texto recuperado mediante OCR local", html);
    }

    [Fact]
    public async Task ConvertAsync_RepeatedCalls_GeneratesUniqueFilesWithoutOverwriting()
    {
        string pdfPath = CreateNarrativePdf();
        var converter = new PdfToEpubConverterService();
        string outDir = Path.Combine(_tempDir, "dup_out");

        var first = await converter.ConvertAsync(new PdfConversionOptions
        {
            SourcePdfPath = pdfPath,
            OutputDirectory = outDir,
            TitleOverride = "Mi Novela"
        });
        var second = await converter.ConvertAsync(new PdfConversionOptions
        {
            SourcePdfPath = pdfPath,
            OutputDirectory = outDir,
            TitleOverride = "Mi Novela"
        });

        Assert.NotEqual(first.OutputEpubPath, second.OutputEpubPath);
        Assert.True(File.Exists(first.OutputEpubPath));
        Assert.True(File.Exists(second.OutputEpubPath));
    }

    [Fact]
    public async Task ConvertAsync_CanceledToken_ThrowsAndCleansTemporaryFiles()
    {
        string pdfPath = CreateNarrativePdf();
        var converter = new PdfToEpubConverterService();
        string outDir = Path.Combine(_tempDir, "cancel_out");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            converter.ConvertAsync(new PdfConversionOptions
            {
                SourcePdfPath = pdfPath,
                OutputDirectory = outDir
            }, cancellationToken: cts.Token));

        if (Directory.Exists(outDir))
        {
            Assert.Empty(Directory.GetFiles(outDir, "*.tmp"));
        }
    }

    private sealed class FakePdfRenderer : IPdfRendererService
    {
        public Task<int> GetPageCountAsync(string filePath, CancellationToken cancellationToken = default)
            => Task.FromResult(2);

        public Task<byte[]?> RenderPageBytesAsync(string filePath, int pageIndex, int? targetWidth = null, CancellationToken cancellationToken = default)
            => Task.FromResult<byte[]?>(new byte[] { 1, 2, 3, 4 });
    }

    private sealed class FakeOcrExtractor : IPageTextExtractor
    {
        public bool IsAvailable => true;
        public string LanguageTag => "es-ES";

        public Task<OcrPageResult?> ExtractAsync(byte[] pageImage, CancellationToken cancellationToken = default)
            => Task.FromResult<OcrPageResult?>(new OcrPageResult(
                "Texto recuperado mediante OCR local sin conexión.\n\nSegundo párrafo limpio.",
                Array.Empty<OcrWordBox>()));
    }
}
