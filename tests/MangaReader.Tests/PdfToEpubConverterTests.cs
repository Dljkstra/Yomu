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

    [Fact]
    public async Task ConvertAsync_RealWorldMultilineHeadingsWideMarginFoliosSubheadingsAndSystemAuthor_ProducesCleanBalancedEpub()
    {
        var builder = new PdfDocumentBuilder();
        builder.DocumentInformation.Title = "";
        builder.DocumentInformation.Author = "SYSTEM";

        string arialPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf");
        string arialBoldPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arialbd.ttf");
        bool hasTrueType = File.Exists(arialPath) && File.Exists(arialBoldPath);

        var bodyFont = hasTrueType
            ? builder.AddTrueTypeFont(File.ReadAllBytes(arialPath))
            : builder.AddStandard14Font(Standard14Font.Helvetica);
        var headingFont = hasTrueType
            ? builder.AddTrueTypeFont(File.ReadAllBytes(arialBoldPath))
            : builder.AddStandard14Font(Standard14Font.HelveticaBold);

        // Página 1: Portadilla con título multilínea + sigla editorial corta + folio "2" a ~13% del borde (110pt de 842pt)
        var p1 = builder.AddPage(PageSize.A4);
        p1.AddText("EL CAMINO AL YO SUPERIOR", 18, new PdfPoint(120, 680), headingFont);
        p1.AddText(hasTrueType ? "SEGÚN LOS KAHUNAS" : "SEGUN LOS KAHUNAS", 18, new PdfPoint(150, 654), headingFont);
        p1.AddText("F E E U", 11, new PdfPoint(260, 220), bodyFont);
        p1.AddText("2", 10, new PdfPoint(295, 110), bodyFont);

        // Página 2: Capítulo con encabezado en 2 líneas + subsección 3.2.2. + oración cortada a mitad antes del folio "17" (a 115pt > 10%)
        var p2 = builder.AddPage(PageSize.A4);
        p2.AddText(hasTrueType ? "3. CONCEPTOS BÁSICOS DE LA" : "3. CONCEPTOS BASICOS DE LA", 16, new PdfPoint(72, 740), headingFont);
        p2.AddText(hasTrueType ? "PSICOLOGÍA HUNA." : "PSICOLOGIA HUNA.", 16, new PdfPoint(72, 718), headingFont);
        p2.AddText("3.2.2. EL UHANE O YO MEDIO.", 11, new PdfPoint(72, 675), headingFont);
        p2.AddText(hasTrueType
            ? "Es el yo medio quien programa la consciencia existente en el yo básico, imprimiendo en él las nociones del bien y del mal,"
            : "Es el yo medio quien programa la consciencia existente en el yo basico, imprimiendo en el las nociones del bien y del mal,",
            11, new PdfPoint(72, 640), bodyFont);
        p2.AddText("17", 10, new PdfPoint(295, 115), bodyFont);

        // Página 3: Continuación de la oración de pág. 2 + nuevo capítulo con título de 2 líneas + glifo duplicado É+E + corte antes de folio "28"
        var p3 = builder.AddPage(PageSize.A4);
        p3.AddText("de lo cierto o errado. Solamente el yo medio puede decidir con voluntad consciente.", 11, new PdfPoint(72, 740), bodyFont);
        p3.AddText(hasTrueType ? "4. ¿CÓMO PONER" : "4. COMO PONER", 16, new PdfPoint(72, 680), headingFont);
        p3.AddText(hasTrueType ? "EN PRÁCTICA EL HUNA?" : "EN PRACTICA EL HUNA?", 16, new PdfPoint(72, 658), headingFont);
        if (hasTrueType)
        {
            p3.AddText("É", 11, new PdfPoint(72, 615), bodyFont);
        }
        p3.AddText(hasTrueType
            ? "Ella actúa si esos conocimientos fuesen puestos en práctica con constancia."
            : "EElla actua si esos conocimientos fuesen puestos en practica con constancia.",
            11, new PdfPoint(72, 615), bodyFont);
        p3.AddText("Como somos tres yoes en evolución diferente, Huna no condena que la persona intente", 11, new PdfPoint(72, 570), bodyFont);
        p3.AddText("28", 10, new PdfPoint(295, 112), bodyFont);

        // Página 4: Continuación de la frase ("obtener, usando sus principios...") + folio "29" a 112pt
        var p4 = builder.AddPage(PageSize.A4);
        p4.AddText("obtener, usando sus principios, bienes materiales respetando la ley de no perjudicar a nadie.", 11, new PdfPoint(72, 740), bodyFont);
        p4.AddText("29", 10, new PdfPoint(295, 112), bodyFont);

        string pdfPath = Path.Combine(_tempDir, "(Ceres Elisa Da Fonseca Rosas) - El camino al Yo Superior.pdf");
        File.WriteAllBytes(pdfPath, builder.Build());

        var converter = new PdfToEpubConverterService();
        var result = await converter.ConvertAsync(new PdfConversionOptions
        {
            SourcePdfPath = pdfPath,
            OutputDirectory = Path.Combine(_tempDir, "realworld_out"),
            Language = "es"
        });

        // 1. El autor basura "SYSTEM" fue descartado y se infirió la autora real desde "(Autor) - Título"
        Assert.Equal("Ceres Elisa Da Fonseca Rosas", result.Author);

        // 2. La portadilla residual ("F E E U") no generó un capítulo basura truncado, y los 2 capítulos reales tienen títulos completos
        using var engine = new EpubReaderEngine();
        Assert.True(await engine.LoadAsync(result.OutputEpubPath));
        var spine = engine.Spine;
        Assert.Equal(2, spine.Count);

        Assert.Contains("3. CONCEPTOS", spine[0].Title);
        Assert.Contains("HUNA.", spine[0].Title);

        Assert.Contains("4.", spine[1].Title);
        Assert.Contains("PONER EN", spine[1].Title);
        Assert.Contains("HUNA?", spine[1].Title);

        // 3. El subtítulo 3.2.2 se renderizó como <h2> y el folio "17" NO se coló en mitad de la oración
        string ch1Html = await engine.RenderChapterHtmlAsync(spine[0].Id, EpubTheme.Dark, 18, "Georgia", 1.6, 40);
        Assert.Contains("<h2>3.2.2. EL UHANE O YO MEDIO.</h2>", ch1Html);
        Assert.Contains("del bien y del mal, de lo cierto o errado.", ch1Html);
        Assert.DoesNotContain("mal, 17 de", ch1Html);

        // 4. En el capítulo 4: glifo duplicado corregido ("Ella"), oración continua sin corte entre páginas y sin folios "28" ni "29"
        string ch2Html = await engine.RenderChapterHtmlAsync(spine[1].Id, EpubTheme.Dark, 18, "Georgia", 1.6, 40);
        Assert.Contains("Ella act", ch2Html);
        Assert.DoesNotContain("ÉElla", ch2Html);
        Assert.DoesNotContain("EElla", ch2Html);
        Assert.Contains("que la persona intente obtener, usando sus principios", ch2Html);
        Assert.DoesNotContain("28 obtener", ch2Html);
        Assert.DoesNotContain("<p>29</p>", ch2Html);
    }

    [Fact]
    public async Task ConvertAsync_BodyLineStartingWithLowercaseParteAndWordPrinterTitle_DoesNotSplitMidSentenceOrKeepWordTitle()
    {
        var builder = new PdfDocumentBuilder();
        builder.DocumentInformation.Title = "(Microsoft Word - Documento1.doc)";
        builder.DocumentInformation.Author = "Usuario";

        var bodyFont = builder.AddStandard14Font(Standard14Font.Helvetica);
        var headingFont = builder.AddStandard14Font(Standard14Font.HelveticaBold);

        var p1 = builder.AddPage(PageSize.A4);
        p1.AddText("1. INTRODUCCION PRACTICA", 16, new PdfPoint(72, 740), headingFont);
        p1.AddText("Cuando una persona decide participar activamente y tomar", 11, new PdfPoint(72, 690), bodyFont);
        p1.AddText("parte en la plegaria cotidiana obtiene serenidad constante.", 11, new PdfPoint(72, 674), bodyFont);
        p1.AddText("BIBLIOGRAFIA", 16, new PdfPoint(72, 610), headingFont);
        p1.AddText("INTRODUCTION TO HUNA", 12, new PdfPoint(72, 575), headingFont);
        p1.AddText("SHORT TALKS ON HUNA", 12, new PdfPoint(72, 555), headingFont);

        string pdfPath = Path.Combine(_tempDir, "(Autor Real) - Manual Practico.pdf");
        File.WriteAllBytes(pdfPath, builder.Build());

        var converter = new PdfToEpubConverterService();
        var inspection = await converter.InspectAsync(pdfPath);
        Assert.Null(inspection.DetectedTitle);
        Assert.Equal("Autor Real", inspection.DetectedAuthor);

        var result = await converter.ConvertAsync(new PdfConversionOptions
        {
            SourcePdfPath = pdfPath,
            OutputDirectory = Path.Combine(_tempDir, "parte_out"),
            Language = "es"
        });

        Assert.Equal("Manual Practico", result.Title);
        Assert.Equal("Autor Real", result.Author);
        Assert.Equal(2, result.ChapterCount);

        using var engine = new EpubReaderEngine();
        Assert.True(await engine.LoadAsync(result.OutputEpubPath));
        Assert.Equal(2, engine.Spine.Count);
        Assert.Equal("1. INTRODUCCION PRACTICA", engine.Spine[0].Title);
        Assert.Equal("BIBLIOGRAFIA", engine.Spine[1].Title);

        string ch1Html = await engine.RenderChapterHtmlAsync(engine.Spine[0].Id, EpubTheme.Dark, 18, "Georgia", 1.6, 40);
        Assert.Contains("tomar parte en la plegaria cotidiana", ch1Html);
    }

    [Fact]
    public async Task ConvertAsync_ControlCharactersInText_SanitizesXmlAndLoadsCleanlyInEngine()
    {
        string dirty = "Capitulo\u000B 1\u0007: El \u001FDespertar";
        string cleaned = PdfToEpubConverterService.StripInvalidXmlChars(dirty);
        Assert.DoesNotContain('\u000B', cleaned);
        Assert.DoesNotContain('\u0007', cleaned);
        Assert.DoesNotContain('\u001F', cleaned);
        Assert.Equal("Capitulo 1: El Despertar", cleaned);

        var builder = new PdfDocumentBuilder();
        var bodyFont = builder.AddStandard14Font(Standard14Font.Helvetica);
        var p1 = builder.AddPage(PageSize.A4);
        p1.AddText("1. INICIO LIMPIO", 16, new PdfPoint(72, 740), bodyFont);
        p1.AddText("Texto con caracter valido y flujo normal.", 11, new PdfPoint(72, 690), bodyFont);

        string pdfPath = Path.Combine(_tempDir, "xml_clean.pdf");
        File.WriteAllBytes(pdfPath, builder.Build());

        var converter = new PdfToEpubConverterService();
        var result = await converter.ConvertAsync(new PdfConversionOptions
        {
            SourcePdfPath = pdfPath,
            OutputDirectory = Path.Combine(_tempDir, "xml_out"),
            TitleOverride = "Libro\u000B Seguro\u0008"
        });

        using var engine = new EpubReaderEngine();
        Assert.True(await engine.LoadAsync(result.OutputEpubPath));
        Assert.Single(engine.Spine);
    }

    [Fact]
    public async Task ConvertAsync_StylesQuotesListsFootnotesTocLinksAndTwoColumns_ProducesEditorialEpub()
    {
        var builder = new PdfDocumentBuilder();
        var bodyFont = builder.AddStandard14Font(Standard14Font.Helvetica);
        var italicFont = builder.AddStandard14Font(Standard14Font.HelveticaOblique);
        var boldFont = builder.AddStandard14Font(Standard14Font.HelveticaBold);

        // Página 1: SUMARIO con puntos guía hacia los capítulos
        var p1 = builder.AddPage(PageSize.A4);
        p1.AddText("SUMARIO", 16, new PdfPoint(72, 750), boldFont);
        p1.AddText("1. El Camino Interior .......................... 2", 11, new PdfPoint(72, 710), bodyFont);
        p1.AddText("2. Articulo en Dos Columnas .................... 3", 11, new PdfPoint(72, 690), bodyFont);

        // Página 2: Capítulo 1 con cursiva, negrita, cita sangrada, lista viñeteada, lista numerada y nota al pie
        var p2 = builder.AddPage(PageSize.A4);
        p2.AddText("1. EL CAMINO INTERIOR", 16, new PdfPoint(72, 760), boldFont);
        p2.AddText("Este texto contiene una palabra en", 11, new PdfPoint(72, 725), bodyFont);
        p2.AddText("cursiva", 11, new PdfPoint(252, 725), italicFont);
        p2.AddText("y otra en", 11, new PdfPoint(293, 725), bodyFont);
        p2.AddText("negrita.", 11, new PdfPoint(344, 725), boldFont);

        // Párrafo ancho de referencia para definir márgenes normales del cuerpo
        p2.AddText("Este es un parrafo narrativo completo que se extiende hasta el margen derecho normal de la pagina.", 11, new PdfPoint(72, 705), bodyFont);

        // Cita sangrada por ambos lados (Left=130, más corta hacia la derecha)
        p2.AddText("Quien domina su atencion interior encuentra serenidad.", 11, new PdfPoint(130, 670), italicFont);

        // Lista con viñetas
        p2.AddText("- Primer habito diario de calma.", 11, new PdfPoint(72, 635), bodyFont);
        p2.AddText("- Segundo habito de respiracion.", 11, new PdfPoint(72, 618), bodyFont);

        // Lista numerada
        p2.AddText("1. Observar la mente sin juzgar.", 11, new PdfPoint(72, 575), bodyFont);
        p2.AddText("2. Respirar profundamente tres veces.", 11, new PdfPoint(72, 558), bodyFont);

        // Nota al pie en fuente pequeña al final de página
        p2.AddText("1. Nota aclaratoria al pie sobre la practica tradicional.", 8, new PdfPoint(72, 120), bodyFont);

        // Página 3: Capítulo 2 en 2 columnas reales (>= 18 palabras por columna)
        var p3 = builder.AddPage(PageSize.A4);
        p3.AddText("2. ARTICULO EN DOS COLUMNAS", 16, new PdfPoint(72, 760), boldFont);
        double yLeft = 720;
        for (int i = 0; i < 6; i++)
        {
            p3.AddText($"Columna izquierda linea {i + 1} con texto continuo.", 10.5, new PdfPoint(50, yLeft), bodyFont);
            yLeft -= 16;
        }
        double yRight = 720;
        for (int i = 0; i < 6; i++)
        {
            p3.AddText($"Columna derecha linea {i + 1} que sigue despues.", 10.5, new PdfPoint(335, yRight), bodyFont);
            yRight -= 16;
        }

        // Página 4: Continuación de 2 columnas para superar el umbral >= 40% de diseño complejo
        var p4 = builder.AddPage(PageSize.A4);
        yLeft = 740;
        for (int i = 0; i < 6; i++)
        {
            p4.AddText($"Segunda pagina izquierda {i + 1} con contenido.", 10.5, new PdfPoint(50, yLeft), bodyFont);
            yLeft -= 16;
        }
        yRight = 740;
        for (int i = 0; i < 6; i++)
        {
            p4.AddText($"Segunda pagina derecha {i + 1} con contenido.", 10.5, new PdfPoint(335, yRight), bodyFont);
            yRight -= 16;
        }

        string pdfPath = Path.Combine(_tempDir, "editorial_completo.pdf");
        File.WriteAllBytes(pdfPath, builder.Build());

        var converter = new PdfToEpubConverterService();
        var inspection = await converter.InspectAsync(pdfPath);
        Assert.True(inspection.IsComplexLayout);

        var result = await converter.ConvertAsync(new PdfConversionOptions
        {
            SourcePdfPath = pdfPath,
            OutputDirectory = Path.Combine(_tempDir, "editorial_out"),
            Language = "es"
        });

        Assert.Equal(3, result.ChapterCount);

        using var engine = new EpubReaderEngine();
        Assert.True(await engine.LoadAsync(result.OutputEpubPath));

        string sumarioHtml = await engine.RenderChapterHtmlAsync(engine.Spine[0].Id, EpubTheme.Light, 16, "Segoe UI", 1.6, 40);
        Assert.Contains("href=\"chapter_002.xhtml\"", sumarioHtml);
        Assert.Contains("href=\"chapter_003.xhtml\"", sumarioHtml);

        string ch1Html = await engine.RenderChapterHtmlAsync(engine.Spine[1].Id, EpubTheme.Light, 16, "Segoe UI", 1.6, 40);
        Assert.Contains("<em>cursiva</em>", ch1Html);
        Assert.Contains("<strong>negrita.</strong>", ch1Html);
        Assert.Contains("<blockquote>", ch1Html);
        Assert.Contains("<ul>", ch1Html);
        Assert.Contains("<ol>", ch1Html);
        Assert.Contains("<section class=\"footnotes\">", ch1Html);
        Assert.Contains("Nota aclaratoria al pie", ch1Html);

        string ch2Html = await engine.RenderChapterHtmlAsync(engine.Spine[2].Id, EpubTheme.Light, 16, "Segoe UI", 1.6, 40);
        int idxLeft = ch2Html.IndexOf("Columna izquierda linea 6", StringComparison.Ordinal);
        int idxRight = ch2Html.IndexOf("Columna derecha linea 1", StringComparison.Ordinal);
        Assert.True(idxLeft >= 0 && idxRight > idxLeft, "La columna izquierda debe quedar completa antes de la columna derecha.");
    }

    [Fact]
    public async Task Security_ReservedWindowsFilenamesLongTitlesAndAdversarialDots_AreHandledSafelyAndFast()
    {
        Assert.Equal("_CON", PdfToEpubConverterService.SanitizeFileName("CON"));
        Assert.Equal("_nul", PdfToEpubConverterService.SanitizeFileName("nul"));
        Assert.Equal("_COM1", PdfToEpubConverterService.SanitizeFileName("COM1"));
        Assert.DoesNotContain("..", PdfToEpubConverterService.SanitizeFileName("..\\..\\evil"));
        Assert.True(PdfToEpubConverterService.SanitizeFileName(new string('A', 250)).Length <= 120);

        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var p1 = builder.AddPage(PageSize.A4);
        p1.AddText("SUMARIO", 16, new PdfPoint(72, 750), font);
        p1.AddText(new string('.', 3500) + "X", 10, new PdfPoint(72, 700), font);
        p1.AddText("1. " + new string(' ', 2000) + "99", 10, new PdfPoint(72, 680), font);

        string pdfPath = Path.Combine(_tempDir, "redos_security.pdf");
        File.WriteAllBytes(pdfPath, builder.Build());

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var converter = new PdfToEpubConverterService();
        var res = await converter.ConvertAsync(new PdfConversionOptions
        {
            SourcePdfPath = pdfPath,
            OutputDirectory = Path.Combine(_tempDir, "sec_out"),
            TitleOverride = "CON"
        });
        sw.Stop();

        Assert.True(sw.ElapsedMilliseconds < 2000, $"Posible ReDoS detectado: {sw.ElapsedMilliseconds}ms");
        Assert.True(File.Exists(res.OutputEpubPath));
        Assert.StartsWith("_CON", Path.GetFileNameWithoutExtension(res.OutputEpubPath));
    }

    [Fact]
    public async Task ConvertAsync_SceneBreaksAndExplicitEmptyAuthor_EmitsHrAndRespectsBlankAuthor()
    {
        var builder = new PdfDocumentBuilder();
        var bodyFont = builder.AddStandard14Font(Standard14Font.Helvetica);
        var boldFont = builder.AddStandard14Font(Standard14Font.HelveticaBold);

        var p1 = builder.AddPage(PageSize.A4);
        p1.AddText("1. PRIMERA ESCENA", 16, new PdfPoint(72, 740), boldFont);
        p1.AddText("El protagonista observa el horizonte en completo silencio.", 11, new PdfPoint(72, 700), bodyFont);
        p1.AddText("* * *", 11, new PdfPoint(270, 665), bodyFont);
        p1.AddText("~ ~ ~", 11, new PdfPoint(270, 645), bodyFont);
        p1.AddText("Horas mas tarde regreso a la ciudad iluminada.", 11, new PdfPoint(72, 610), bodyFont);

        string pdfPath = Path.Combine(_tempDir, "(Autor Detectado) - Novela Corta.pdf");
        File.WriteAllBytes(pdfPath, builder.Build());

        var converter = new PdfToEpubConverterService();
        var res = await converter.ConvertAsync(new PdfConversionOptions
        {
            SourcePdfPath = pdfPath,
            OutputDirectory = Path.Combine(_tempDir, "scene_out"),
            AuthorOverride = "",
            HasExplicitAuthorOverride = true,
            Language = "es"
        });

        Assert.Null(res.Author);
        Assert.Equal("Novela Corta", res.Title);
        Assert.Equal(1, res.ChapterCount);

        using var engine = new EpubReaderEngine();
        Assert.True(await engine.LoadAsync(res.OutputEpubPath));
        string html = await engine.RenderChapterHtmlAsync(engine.Spine[0].Id, EpubTheme.Dark, 18, "Georgia", 1.6, 40);

        Assert.Contains("<hr class=\"scene-break\" />", html);
        Assert.DoesNotContain("* * *", html);
        Assert.DoesNotContain("~ ~ ~", html);
        // Dos separadores consecutivos se colapsan en uno solo
        int firstHr = html.IndexOf("scene-break", StringComparison.Ordinal);
        int secondHr = html.IndexOf("scene-break", firstHr + 1, StringComparison.Ordinal);
        Assert.Equal(-1, secondHr);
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
