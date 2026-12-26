using System.IO.Compression;
using MangaReader.Domain.Models;
using MangaReader.Infrastructure.Data;
using MangaReader.Infrastructure.Services;
using Microsoft.Data.Sqlite;

namespace MangaReader.Tests;

public sealed class LibraryBackupServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _dbPath;
    private readonly string _coversDir;

    public LibraryBackupServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"yomu_backup_tests_{Guid.NewGuid():N}");
        _dbPath = Path.Combine(_tempDir, "library.db");
        _coversDir = Path.Combine(_tempDir, "Covers");
        Directory.CreateDirectory(_coversDir);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    [Fact]
    public async Task CreateAndRestoreBackup_WalModeDatabaseAndCovers_RestoresIntact()
    {
        var ctx = new SqliteDatabaseContext(_dbPath);
        var repo = new SqliteBookRepository(ctx);
        var book = new Book
        {
            Title = "Libro Respaldo QA",
            Author = "Autor QA",
            FilePath = Path.Combine(_tempDir, "libro.epub"),
            FileName = "libro.epub",
            Format = FormatType.Epub,
            ContentType = ContentType.Book,
            CurrentPage = 7,
            TotalPages = 20,
            ReadingPosition = 35.0
        };
        await repo.AddAsync(book);

        string coverFile = Path.Combine(_coversDir, "cover_qa.png");
        byte[] coverBytes = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3 };
        await File.WriteAllBytesAsync(coverFile, coverBytes);

        // Mantener una conexión activa en WAL para simular respaldo en caliente
        using var liveConn = ctx.CreateConnection();
        string backupPath = Path.Combine(_tempDir, "test.yomubackup");
        bool created = await LibraryBackupService.CreateBackupAsync(_dbPath, _coversDir, backupPath);
        Assert.True(created);
        Assert.True(File.Exists(backupPath));

        liveConn.Close();
        SqliteConnection.ClearAllPools();

        // Simular pérdida de portada y modificación/corrupción de BD
        File.Delete(coverFile);
        await File.WriteAllTextAsync(_dbPath, "corrupted data");

        bool restored = await LibraryBackupService.RestoreBackupAsync(backupPath, _dbPath, _coversDir);
        Assert.True(restored);
        Assert.True(File.Exists(coverFile));
        Assert.Equal(coverBytes, await File.ReadAllBytesAsync(coverFile));

        var restoredCtx = new SqliteDatabaseContext(_dbPath);
        var restoredRepo = new SqliteBookRepository(restoredCtx);
        var allBooks = await restoredRepo.GetAllAsync(ContentType.Book, includeHidden: true);
        Assert.Single(allBooks);
        Assert.Equal("Libro Respaldo QA", allBooks[0].Title);
        Assert.Equal(7, allBooks[0].CurrentPage);
    }

    [Fact]
    public async Task RestoreBackup_RejectsMissingDbCorruptSqliteAndZipSlip()
    {
        string destDb = Path.Combine(_tempDir, "target", "library.db");
        string destCovers = Path.Combine(_tempDir, "target", "Covers");

        // 1. ZIP sin library.db
        string noDbZip = Path.Combine(_tempDir, "nodb.yomubackup");
        using (var zip = ZipFile.Open(noDbZip, ZipArchiveMode.Create))
        {
            var e = zip.CreateEntry("other.txt");
            using var w = new StreamWriter(e.Open());
            w.Write("hello");
        }
        Assert.False(await LibraryBackupService.RestoreBackupAsync(noDbZip, destDb, destCovers));

        // 2. ZIP con library.db corrupto (no-SQLite)
        string corruptDbZip = Path.Combine(_tempDir, "corrupt.yomubackup");
        using (var zip = ZipFile.Open(corruptDbZip, ZipArchiveMode.Create))
        {
            var e = zip.CreateEntry("library.db");
            using var w = new StreamWriter(e.Open());
            w.Write("not a sqlite file");
        }
        Assert.False(await LibraryBackupService.RestoreBackupAsync(corruptDbZip, destDb, destCovers));

        // 3. ZIP malicioso con path traversal (Zip Slip)
        string slipZip = Path.Combine(_tempDir, "slip.yomubackup");
        string outsideFile = Path.Combine(_tempDir, "evil_escaped.txt");
        using (var zip = ZipFile.Open(slipZip, ZipArchiveMode.Create))
        {
            var e = zip.CreateEntry("../evil_escaped.txt");
            using var w = new StreamWriter(e.Open());
            w.Write("escaped");
        }
        Assert.False(await LibraryBackupService.RestoreBackupAsync(slipZip, destDb, destCovers));
        Assert.False(File.Exists(outsideFile));
    }
}
