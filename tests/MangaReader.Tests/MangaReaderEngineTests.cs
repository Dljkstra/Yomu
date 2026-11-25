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

        using var streamPage2 = await engine.GetPageStreamAsync(2);
        Assert.NotNull(streamPage2);
        Assert.Equal(3, streamPage2!.Length);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(100)]
    public async Task MangaReaderEngine_InvalidPageIndex_ReturnsNull(int invalidIndex)
    {
        using var engine = new MangaReaderEngine();
        await engine.LoadAsync(_testZipPath);

        var bytes = await engine.GetPageBytesAsync(invalidIndex);
        Assert.Null(bytes);

        var stream = await engine.GetPageStreamAsync(invalidIndex);
        Assert.Null(stream);
    }

    [Fact]
    public async Task MangaReaderEngine_NonExistentFile_ReturnsFalse()
    {
        using var engine = new MangaReaderEngine();
        bool loaded = await engine.LoadAsync(@"C:\non_existent_folder_xyz\fake_file.cbz");

        Assert.False(loaded);
        Assert.Equal(0, engine.TotalPages);
        Assert.Empty(engine.Pages);
    }

    [Fact]
    public async Task MangaReaderEngine_ConcurrentRequestsForSamePage_AreDeduplicatedAndConsistent()
    {
        using var engine = new MangaReaderEngine();
        Assert.True(await engine.LoadAsync(_testZipPath));

        var tasks = Enumerable.Range(0, 12)
            .Select(_ => engine.GetPageBytesAsync(1))
            .ToArray();

        var results = await Task.WhenAll(tasks);

        Assert.All(results, bytes =>
        {
            Assert.NotNull(bytes);
            Assert.Equal(new byte[] { 1, 1, 1 }, bytes);
        });
    }

    [Fact]
    public async Task MangaReaderEngine_ImageFolder_LoadsAndSortsNaturally()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"img_folder_{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(folder, "10.png"), new byte[] { 10 });
            await File.WriteAllBytesAsync(Path.Combine(folder, "2.png"), new byte[] { 2 });
            await File.WriteAllBytesAsync(Path.Combine(folder, "1.png"), new byte[] { 1 });
            await File.WriteAllTextAsync(Path.Combine(folder, "notes.txt"), "ignore");

            using var engine = new MangaReaderEngine();
            Assert.True(await engine.LoadAsync(folder));
            Assert.Equal(3, engine.TotalPages);
            Assert.Equal("1.png", engine.Pages[0].DisplayName);
            Assert.Equal("2.png", engine.Pages[1].DisplayName);
            Assert.Equal("10.png", engine.Pages[2].DisplayName);

            var page2 = await engine.GetPageBytesAsync(2);
            Assert.Equal(new byte[] { 2 }, page2);
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch { }
        }
    }

    public void Dispose()
    {
        if (File.Exists(_testZipPath))
        {
            try { File.Delete(_testZipPath); } catch { /* ignore */ }
        }
    }
}
