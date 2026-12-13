using System.Globalization;
using System.IO.Compression;
using MangaReader.Domain.Models;
using MangaReader.Engines;
using Xunit;

namespace MangaReader.Tests;

public class EpubReaderEngineTests : IDisposable
{
    private readonly string _epubPath;

    public EpubReaderEngineTests()
    {
        _epubPath = Path.Combine(Path.GetTempPath(), $"test_book_{Guid.NewGuid():N}.epub");
        CreateSampleEpub(_epubPath);
    }

    private static void CreateSampleEpub(string path)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);

        var mime = zip.CreateEntry("mimetype", CompressionLevel.NoCompression);
        using (var w = new StreamWriter(mime.Open())) w.Write("application/epub+zip");

        var container = zip.CreateEntry("META-INF/container.xml");
        using (var w = new StreamWriter(container.Open()))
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

        var opf = zip.CreateEntry("OEBPS/content.opf");
        using (var w = new StreamWriter(opf.Open()))
        {
            w.Write("""
                <?xml version="1.0" encoding="utf-8"?>
                <package xmlns="http://www.idpf.org/2007/opf" unique-identifier="BookId" version="2.0">
                  <metadata xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:opf="http://www.idpf.org/2007/opf">
                    <dc:identifier id="BookId">urn:uuid:12345678-1234-1234-1234-123456789012</dc:identifier>
                    <dc:title>Libro de Prueba QA</dc:title>
                    <dc:creator>Autor QA</dc:creator>
                    <dc:language>es</dc:language>
                  </metadata>
                  <manifest>
                    <item id="ncx" href="toc.ncx" media-type="application/x-dtbncx+xml"/>
                    <item id="ch1" href="ch1.xhtml" media-type="application/xhtml+xml"/>
                    <item id="img1" href="images/fig1.png" media-type="image/png"/>
                  </manifest>
                  <spine toc="ncx">
                    <itemref idref="ch1"/>
                  </spine>
                </package>
                """);
        }

        var ncx = zip.CreateEntry("OEBPS/toc.ncx");
        using (var w = new StreamWriter(ncx.Open()))
        {
            w.Write("""
                <?xml version="1.0" encoding="UTF-8"?>
                <ncx xmlns="http://www.daisy.org/z3986/2005/ncx/" version="2005-1">
                  <head>
                    <meta name="dtb:uid" content="urn:uuid:12345678-1234-1234-1234-123456789012"/>
                  </head>
                  <docTitle><text>Libro de Prueba QA</text></docTitle>
                  <navMap>
                    <navPoint id="nav1" playOrder="1">
                      <navLabel><text>Capítulo 1: Inicio</text></navLabel>
                      <content src="ch1.xhtml"/>
                    </navPoint>
                  </navMap>
                </ncx>
                """);
        }

        var ch1 = zip.CreateEntry("OEBPS/ch1.xhtml");
        using (var w = new StreamWriter(ch1.Open()))
        {
            w.Write("""
                <html xmlns="http://www.w3.org/1999/xhtml">
                <head><title>Cap 1</title></head>
                <body>
                  <h1>Capítulo Uno</h1>
                  <p onclick="alert(1)">Texto seguro.</p>
                  <a href="javascript:alert(1)">Enlace malicioso</a>
                  <object data="evil.swf"></object>
                  <embed src="evil.swf" />
                  <meta http-equiv="refresh" content="0;url=https://evil.example" />
                  <script>alert('xss');</script>
                  <iframe src="https://evil.example"></iframe>
                  <img src="images/fig1.png" alt="fig"/>
                </body>
                </html>
                """);
        }

        var img = zip.CreateEntry("OEBPS/images/fig1.png");
        using (var s = img.Open())
        {
            // Minimal valid PNG header bytes
            s.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        }
    }

    [Fact]
    public async Task LoadAndRender_SanitizesScriptsEmbedsImagesAndFormatsCssInvariant()
    {
        var prevCulture = CultureInfo.CurrentCulture;
        try
        {
            // Simular cultura con coma decimal (es-ES) para verificar que line-height no rompa CSS
            CultureInfo.CurrentCulture = new CultureInfo("es-ES");

            using var engine = new EpubReaderEngine();
            bool loaded = await engine.LoadAsync(_epubPath);

            Assert.True(loaded);
            Assert.Equal("Libro de Prueba QA", engine.Title);
            Assert.Equal("Autor QA", engine.Author);
            Assert.Single(engine.Spine);
            Assert.Equal("Capítulo 1: Inicio", engine.Spine[0].Title);

            string html = await engine.RenderChapterHtmlAsync(
                engine.Spine[0].Id,
                EpubTheme.Dark,
                fontSize: 18.5,
                fontFamily: "Georgia",
                lineHeight: 1.6,
                marginWidth: 48.0);

            Assert.DoesNotContain("<script>", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<iframe", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("onclick=", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("javascript:", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<object", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<embed", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("http-equiv", html, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("data:image/png;base64,", html);
            Assert.Contains("line-height: 1.6;", html);
            Assert.Contains("font-size: 18.5px;", html);
            Assert.Contains("background-color: #181818;", html);
        }
        finally
        {
            CultureInfo.CurrentCulture = prevCulture;
        }
    }

    [Fact]
    public async Task LoadAsync_NonExistentFile_ReturnsFalse()
    {
        using var engine = new EpubReaderEngine();
        bool loaded = await engine.LoadAsync(Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}.epub"));
        Assert.False(loaded);
        Assert.Empty(engine.Spine);
    }

    public void Dispose()
    {
        try { if (File.Exists(_epubPath)) File.Delete(_epubPath); } catch { }
    }
}
