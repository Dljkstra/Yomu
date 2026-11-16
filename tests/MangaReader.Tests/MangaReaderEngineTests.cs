using System.IO.Compression;
using MangaReader.Engines;
using Xunit;

namespace MangaReader.Tests;

public class MangaReaderEngineTests : IDisposable
{
    private readonly string _testZipPath;

    public MangaReaderEngineTests()
    {
        _testZipPath = Path.Combine(Path.GetTempPath(), $"test_comic_{Guid.NewGuid():N}.cbz");
        using var zip = ZipFile.Open(_testZipPath, ZipArchiveMode.Create);

        // Añadir páginas desordenadas lexicográficamente
        var entry10 = zip.CreateEntry("page10.jpg");
        using (var s = entry10.Open()) s.Write(new byte[] { 10, 10, 10 });

        var entry2 = zip.CreateEntry("page2.jpg");
        using (var s = entry2.Open()) s.Write(new byte[] { 2, 2, 2 });

        var entry1 = zip.CreateEntry("page1.jpg");
        using (var s = entry1.Open()) s.Write(new byte[] { 1, 1, 1 });
    }

    [Fact]
    public async Task MangaReaderEngine_SortsPagesNaturally()
    {
        using var engine = new MangaReaderEngine();
        bool loaded = await engine.LoadAsync(_testZipPath);

        Assert.True(loaded);
        Assert.Equal(3, engine.TotalPages);

        Assert.Equal("page1.jpg", engine.Pages[0].DisplayName);
        Assert.Equal("page2.jpg", engine.Pages[1].DisplayName);
        Assert.Equal("page10.jpg", engine.Pages[2].DisplayName);

        // Obtener bytes de página 2
        var bytesPage2 = await engine.GetPageBytesAsync(2);
        Assert.NotNull(bytesPage2);
        Assert.Equal(new byte[] { 2, 2, 2 }, bytesPage2);
    }

    public void Dispose()
    {
        if (File.Exists(_testZipPath))
        {
            try { File.Delete(_testZipPath); } catch { /* ignore */ }
        }
    }
}
