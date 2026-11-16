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
}
