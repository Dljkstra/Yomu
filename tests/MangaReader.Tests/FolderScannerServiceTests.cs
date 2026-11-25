using System.IO.Compression;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using MangaReader.Infrastructure.Data;
using MangaReader.Infrastructure.Services;
using Xunit;

namespace MangaReader.Tests;

/// <summary>
/// Verifica el comportamiento del escáner de carpetas:
/// 1) Solo indexa documentos conocidos (PDF/EPUB/CBZ...), NUNCA imágenes sueltas.
/// 2) Funciona en un hilo de fondo (sin depender del hilo de UI), como en producción.
/// </summary>
public class FolderScannerServiceTests : IDisposable
{
    private readonly string _scanDir;
    private readonly string _coversDir;
    private readonly string _dbPath;
    private readonly string _testRoot;
    private readonly SqliteDatabaseContext _context;
    private readonly SqliteBookRepository _bookRepo;
    private readonly FolderScannerService _scanner;

    public FolderScannerServiceTests()
    {
        string guid = Guid.NewGuid().ToString("N");
        // El escáner ignora rutas con segmentos "appdata"/"temp" (comportamiento correcto
        // en producción). Por eso NO usamos Path.GetTempPath() (…\AppData\Local\Temp),
        // sino una carpeta neutra junto al ensamblado de tests para que los archivos
        // realmente se procesen.
        string testRoot = Path.Combine(AppContext.BaseDirectory, $"scan_probe_{guid}");
        _scanDir = Path.Combine(testRoot, "Biblioteca");
        _coversDir = Path.Combine(testRoot, "Covers");
        _dbPath = Path.Combine(testRoot, "library.db");
        Directory.CreateDirectory(_scanDir);
        Directory.CreateDirectory(_coversDir);
        _testRoot = testRoot;

        _context = new SqliteDatabaseContext(_dbPath);
        _bookRepo = new SqliteBookRepository(_context);
        var settingsRepo = new SqliteSettingsRepository(_context);
        var detection = new FileDetectionService();
        var covers = new CoverService(_coversDir);
        _scanner = new FolderScannerService(_bookRepo, settingsRepo, detection, covers);
    }

    [Fact]
    public async Task ScanFolder_OnlyDocuments_IgnoresStandaloneImages()
    {
        // Documentos conocidos: PDF, EPUB y CBZ.
        await File.WriteAllBytesAsync(
            Path.Combine(_scanDir, "manga.pdf"),
            "%PDF-1.7\n1 0 obj\n<<>>\nendobj"u8.ToArray());

        string epubPath = Path.Combine(_scanDir, "libro.epub");
        using (var zip = ZipFile.Open(epubPath, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("mimetype", CompressionLevel.NoCompression);
            using var w = new StreamWriter(entry.Open());
            w.Write("application/epub+zip");
        }

        string cbzPath = Path.Combine(_scanDir, "capitulo.cbz");
        using (var zip = ZipFile.Open(cbzPath, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("page01.jpg");
            using var s = entry.Open();
            s.Write(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46 });
        }

        // Imágenes sueltas: NO deben indexarse durante el escaneo.
        string looseJpg = Path.Combine(_scanDir, "portada.jpg");
        await File.WriteAllBytesAsync(looseJpg,
            new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x00, 0x00 });
        string loosePng = Path.Combine(_scanDir, "fondo.png");
        await File.WriteAllBytesAsync(loosePng,
            new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0 });

        // Capturar progreso de forma SINCRÓNICA (un IProgress propio, no Progress<T>).
        // Progress<T> real marshala sus callbacks de forma asíncrona al contexto capturado,
        // lo que en un entorno de test (sin SynchronizationContext de UI) resultaría en
        // una carrera. La app en producción sí usa Progress<T> creado en el hilo de UI.
        ScanProgressReport? last = null;
        var prog = new SyncProgress<ScanProgressReport>(r => last = r);

        // Ejecutar el escaneo en un hilo de fondo (igual que la app tras el fix de Task.Run),
        // lo que demuestra que ScanFolderAsync no necesita el hilo de UI y puede correrte
        // fuera de él sin bloquearlo.
        await Task.Run(() => _scanner.ScanFolderAsync(_scanDir, recursive: false, prog));

        Assert.NotNull(last);
        Assert.True(
            last!.FilesAdded == 3,
            $"discovered={last.FilesDiscovered} processed={last.FilesProcessed} added={last.FilesAdded} skipped={last.FilesSkipped}");

        HashSet<string> imported = await _bookRepo.GetAllFilePathsAsync();

        // Los tres documentos se indexan.
        Assert.Contains(imported, p => p.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(imported, p => p.EndsWith(".epub", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(imported, p => p.EndsWith(".cbz", StringComparison.OrdinalIgnoreCase));

        // Ninguna imagen suelta se cuela en la biblioteca.
        Assert.DoesNotContain(imported, p => string.Equals(p, looseJpg, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(imported, p => string.Equals(p, loosePng, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(3, imported.Count);
    }

    [Fact]
    public async Task ScanFolder_WithTargetContentType_AssignsSpecifiedContentType()
    {
        string bookDir = Path.Combine(_testRoot, "LibrosEspeciales");
        Directory.CreateDirectory(bookDir);

        await File.WriteAllBytesAsync(
            Path.Combine(bookDir, "documento.pdf"),
            "%PDF-1.7\n1 0 obj\n<<>>\nendobj"u8.ToArray());

        await _scanner.ScanFolderAsync(bookDir, recursive: false, targetContentType: ContentType.Book);

        var books = await _bookRepo.GetAllAsync();
        var added = books.FirstOrDefault(b => b.FilePath.EndsWith("documento.pdf"));
        Assert.NotNull(added);
        Assert.Equal(ContentType.Book, added!.ContentType);
    }

    [Fact]
    public async Task ScanFolder_IgnoresTemporaryFilesAndIgnoredDirectories()
    {
        string subDir = Path.Combine(_scanDir, "test_temp_files");
        Directory.CreateDirectory(subDir);

        // Archivos temporales o descargas a medias
        await File.WriteAllBytesAsync(Path.Combine(subDir, "unfinished.pdf.crdownload"), "%PDF"u8.ToArray());
        await File.WriteAllBytesAsync(Path.Combine(subDir, "download.cbz.part"), new byte[] { 1, 2, 3 });
        await File.WriteAllBytesAsync(Path.Combine(subDir, "archive.epub.tmp"), new byte[] { 4, 5, 6 });

        // Archivo válido dentro de carpeta ignorada (.git)
        string gitDir = Path.Combine(subDir, ".git");
        Directory.CreateDirectory(gitDir);
        await File.WriteAllBytesAsync(Path.Combine(gitDir, "ignored.pdf"), "%PDF-1.7\n"u8.ToArray());

        var report = new ScanProgressReport();
        var prog = new SyncProgress<ScanProgressReport>(r => report = r);

        await _scanner.ScanFolderAsync(subDir, recursive: true, prog);

        var imported = await _bookRepo.GetAllFilePathsAsync();
        Assert.DoesNotContain(imported, p => p.Contains("unfinished") || p.Contains("download.cbz.part") || p.Contains("archive.epub.tmp") || p.Contains("ignored.pdf"));
    }

    [Fact]
    public async Task ScanFolder_NonExistentFolder_CompletesGracefullyWithoutThrowing()
    {
        string nonExistent = Path.Combine(_testRoot, "does_not_exist_xyz");
        var report = new ScanProgressReport();
        var prog = new SyncProgress<ScanProgressReport>(r => report = r);

        await _scanner.ScanFolderAsync(nonExistent, recursive: true, prog);

        Assert.Equal(0, report.FilesDiscovered);
        Assert.Equal(0, report.FilesAdded);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { if (Directory.Exists(_testRoot)) Directory.Delete(_testRoot, true); } catch { }
    }
}

/// <summary>
/// IProgress de captura síncrona para tests: invoca el handler en el mismo hilo
/// que llama a Report, evitando las carreras de Progress<T> (que marshala al contexto).
/// </summary>
internal sealed class SyncProgress<T> : IProgress<T>
{
    private readonly Action<T> _handler;
    public SyncProgress(Action<T> handler) => _handler = handler;
    public void Report(T value) => _handler(value);
}
