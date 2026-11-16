using System.IO.Compression;
using MangaReader.Domain.Models;
using MangaReader.Infrastructure.Services;
using Xunit;

namespace MangaReader.Tests;

public class FileDetectionServiceTests : IDisposable
{
    private readonly string _testDir;
    private readonly FileDetectionService _service;

    public FileDetectionServiceTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), "MangaReader_Tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testDir);
        _service = new FileDetectionService();
    }

    [Fact]
    public async Task DetectFile_RealPdfHeader_ReturnsPdfFormat()
    {
        string filePath = Path.Combine(_testDir, "test.pdf");
        // %PDF- header: 25 50 44 46 2D
        byte[] pdfBytes = "%PDF-1.7\n1 0 obj\n<<>>\nendobj"u8.ToArray();
        await File.WriteAllBytesAsync(filePath, pdfBytes);

        var result = await _service.DetectFileAsync(filePath);

        Assert.Equal(FormatType.Pdf, result.Format);
        Assert.Equal(ContentType.Manga, result.SuggestedContentType);
    }

    [Fact]
    public async Task DetectFile_ZipWithEpubMimetype_ReturnsEpubFormat()
    {
        string filePath = Path.Combine(_testDir, "test_book.epub");
        using (var zip = ZipFile.Open(filePath, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("mimetype", CompressionLevel.NoCompression);
            using var writer = new StreamWriter(entry.Open());
            writer.Write("application/epub+zip");
        }

        var result = await _service.DetectFileAsync(filePath);

        Assert.Equal(FormatType.Epub, result.Format);
        Assert.Equal(ContentType.Book, result.SuggestedContentType);
        Assert.True(result.HasEpubStructure);
    }

    [Fact]
    public async Task DetectFile_ZipWithImages_ReturnsCbzFormat()
    {
        string filePath = Path.Combine(_testDir, "test_manga.cbz");
        using (var zip = ZipFile.Open(filePath, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("page01.jpg");
            using var stream = entry.Open();
            // JPEG magic bytes
            stream.Write(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46 });
        }

        var result = await _service.DetectFileAsync(filePath);

        Assert.Equal(FormatType.Cbz, result.Format);
        Assert.Equal(ContentType.Manga, result.SuggestedContentType);
        Assert.True(result.HasImages);
    }

    [Fact]
    public async Task DetectFile_GenericZipWithoutBooksOrImages_ReturnsErrorMessage()
    {
        string filePath = Path.Combine(_testDir, "random.zip");
        using (var zip = ZipFile.Open(filePath, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("document.txt");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("Texto plano arbitrario sin imágenes");
        }

        var result = await _service.DetectFileAsync(filePath);

        Assert.Equal(FormatType.Unknown, result.Format);
        Assert.NotNull(result.ErrorMessage);
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
        {
            try { Directory.Delete(_testDir, true); } catch { /* ignore */ }
        }
    }
}
