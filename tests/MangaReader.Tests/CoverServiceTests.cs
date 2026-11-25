using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using MangaReader.Infrastructure.Services;
using Xunit;

namespace MangaReader.Tests;

public class CoverServiceTests : IDisposable
{
    private readonly string _testDir;

    public CoverServiceTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), "MangaReader_CoverTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
        {
            try { Directory.Delete(_testDir, true); } catch { }
        }
    }

    private class MockPdfRenderer : IPdfRendererService
    {
        public Task<int> GetPageCountAsync(string filePath, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(10);
        }

        public Task<byte[]?> RenderPageBytesAsync(string filePath, int pageIndex, int? targetWidth = null, CancellationToken cancellationToken = default)
        {
            // Retorna un byte array simulando imagen
            return Task.FromResult<byte[]?>(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 });
        }
    }

    [Fact]
    public async Task GetOrCreateCoverAsync_PdfWithRenderer_GeneratesCover()
    {
        var dummyPdf = Path.Combine(_testDir, "sample.pdf");
        await File.WriteAllTextAsync(dummyPdf, "%PDF-1.7 mock");

        var service = new CoverService(customCoversDir: _testDir, pdfRenderer: new MockPdfRenderer());
        var book = new Book
        {
            Id = "42",
            Title = "Test Manga PDF",
            FilePath = dummyPdf,
            Format = FormatType.Pdf,
            ContentType = ContentType.Manga
        };

        var coverPath = await service.GetOrCreateCoverAsync(book);

        Assert.NotNull(coverPath);
        Assert.True(File.Exists(coverPath));
        Assert.EndsWith(".jpg", coverPath);
    }

    [Fact]
    public async Task SaveCoverBytesAsync_ValidatesImageHeaderAndMinSize()
    {
        var service = new CoverService(customCoversDir: _testDir);
        var book = new Book { Id = "img-check", Title = "Test", FilePath = "fake.cbz" };

        // Rechaza payloads demasiado pequeños o sin cabecera de imagen
        Assert.Null(await service.SaveCoverBytesAsync(book, new byte[100]));
        Assert.Null(await service.SaveCoverBytesAsync(book, new byte[4096])); // ceros = inválido

        // Acepta JPEG válido (>= 2048 bytes)
        var validJpeg = new byte[3000];
        validJpeg[0] = 0xFF;
        validJpeg[1] = 0xD8;
        var saved = await service.SaveCoverBytesAsync(book, validJpeg);
        Assert.NotNull(saved);
        Assert.Equal(saved, book.CoverPath);
        Assert.True(File.Exists(saved));
    }

    [Fact]
    public async Task GetOrCreateCoverAsync_CbzWithComicInfo_PicksDesignatedCover()
    {
        var cbzPath = Path.Combine(_testDir, "comic_info.cbz");
        using (var zip = System.IO.Compression.ZipFile.Open(cbzPath, System.IO.Compression.ZipArchiveMode.Create))
        {
            var p1 = zip.CreateEntry("001.jpg");
            using (var s = p1.Open()) s.Write(new byte[] { 1, 2, 3 });

            var special = zip.CreateEntry("special_cover.jpg");
            using (var s = special.Open()) s.Write(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 99 });

            var xml = zip.CreateEntry("ComicInfo.xml");
            using (var w = new StreamWriter(xml.Open()))
            {
                w.Write("<ComicInfo><Title>Test</Title><CoverImage>special_cover.jpg</CoverImage></ComicInfo>");
            }
        }

        var service = new CoverService(customCoversDir: _testDir);
        var book = new Book
        {
            Id = "cbz-comicinfo",
            Title = "Test",
            FilePath = cbzPath,
            Format = FormatType.Cbz
        };

        var coverPath = await service.GetOrCreateCoverAsync(book);
        Assert.NotNull(coverPath);
        var bytes = await File.ReadAllBytesAsync(coverPath!);
        Assert.Equal(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 99 }, bytes);
    }
}
