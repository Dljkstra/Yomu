using MangaReader.Domain.Models;
using MangaReader.Infrastructure.Data;
using Xunit;

namespace MangaReader.Tests;

public class SqliteRepositoryTests : IDisposable
{
    private readonly string _testDbPath;
    private readonly SqliteDatabaseContext _context;
    private readonly SqliteBookRepository _bookRepo;
    private readonly SqliteCategoryRepository _categoryRepo;
    private readonly SqliteSettingsRepository _settingsRepo;

    public SqliteRepositoryTests()
    {
        _testDbPath = Path.Combine(Path.GetTempPath(), $"test_library_{Guid.NewGuid():N}.db");
        _context = new SqliteDatabaseContext(_testDbPath);
        _bookRepo = new SqliteBookRepository(_context);
        _categoryRepo = new SqliteCategoryRepository(_context);
        _settingsRepo = new SqliteSettingsRepository(_context);
    }

    [Fact]
    public async Task Books_SeparateMangaAndBooks_FilteringWorks()
    {
        var manga = new Book
        {
            Id = "manga-1",
            FilePath = "C:\\test\\onepiece.cbz",
            FileName = "onepiece.cbz",
            Title = "One Piece",
            Format = FormatType.Cbz,
            ContentType = ContentType.Manga
        };

        var book = new Book
        {
            Id = "book-1",
            FilePath = "C:\\test\\dune.epub",
            FileName = "dune.epub",
            Title = "Dune",
            Format = FormatType.Epub,
            ContentType = ContentType.Book
        };

        await _bookRepo.AddAsync(manga);
        await _bookRepo.AddAsync(book);

        var mangas = await _bookRepo.GetAllAsync(ContentType.Manga);
        var books = await _bookRepo.GetAllAsync(ContentType.Book);

        Assert.Single(mangas);
        Assert.Equal("One Piece", mangas[0].Title);

        Assert.Single(books);
        Assert.Equal("Dune", books[0].Title);
    }

    [Fact]
    public async Task Categories_SeparateByTargetType()
    {
        var mangaCat = new Category
        {
            Id = "cat-m-1",
            Name = "Shonen",
            TargetType = ContentType.Manga,
            DisplayOrder = 1
        };

        var bookCat = new Category
        {
            Id = "cat-b-1",
            Name = "Ciencia Ficción",
            TargetType = ContentType.Book,
            DisplayOrder = 1
        };

        await _categoryRepo.AddAsync(mangaCat);
        await _categoryRepo.AddAsync(bookCat);

        var mangaCategories = await _categoryRepo.GetAllAsync(ContentType.Manga);
        var bookCategories = await _categoryRepo.GetAllAsync(ContentType.Book);

        Assert.Single(mangaCategories);
        Assert.Equal("Shonen", mangaCategories[0].Name);

        Assert.Single(bookCategories);
        Assert.Equal("Ciencia Ficción", bookCategories[0].Name);
    }

    [Fact]
    public async Task Books_HideAndRestore_MaintainsDataIntegrity()
    {
        var book = new Book
        {
            Id = "book-hide-1",
            FilePath = "C:\\test\\hidden_book.epub",
            FileName = "hidden_book.epub",
            Title = "Libro Ocultable",
            Format = FormatType.Epub,
            ContentType = ContentType.Book
        };

        await _bookRepo.AddAsync(book);

        // Ocultar
        await _bookRepo.SetHiddenAsync(book.Id, true);

        var visibleBooks = await _bookRepo.GetAllAsync(ContentType.Book, includeHidden: false);
        Assert.Empty(visibleBooks);

        var allBooks = await _bookRepo.GetAllAsync(ContentType.Book, includeHidden: true);
        Assert.Single(allBooks);
        Assert.True(allBooks[0].IsHidden);

        // Restaurar
        await _bookRepo.SetHiddenAsync(book.Id, false);
        var restoredBooks = await _bookRepo.GetAllAsync(ContentType.Book, includeHidden: false);
        Assert.Single(restoredBooks);
        Assert.False(restoredBooks[0].IsHidden);
    }

    [Fact]
    public async Task Books_UpdateProgress_PersistsCorrectly()
    {
        var book = new Book
        {
            Id = "book-prog-1",
            FilePath = "C:\\test\\naruto.cbz",
            FileName = "naruto.cbz",
            Title = "Naruto",
            Format = FormatType.Cbz,
            ContentType = ContentType.Manga,
            TotalPages = 150
        };

        await _bookRepo.AddAsync(book);

        await _bookRepo.UpdateProgressAsync(book.Id, 45, 150, 30.0, scrollOffset: 450.5);

        var updated = await _bookRepo.GetByIdAsync(book.Id);
        Assert.NotNull(updated);
        Assert.Equal(45, updated.CurrentPage);
        Assert.Equal(150, updated.TotalPages);
        Assert.Equal(30.0, updated.ReadingPosition);
        Assert.Equal(450.5, updated.ScrollOffset);
        Assert.NotNull(updated.LastRead);
    }

    [Fact]
    public async Task Settings_PersistThemeAndPreferences()
    {
        var settings = new AppSettings
        {
            Theme = AppThemeMode.Dark,
            EpubDefaultTheme = EpubTheme.Sepia,
            MangaDefaultDirection = ReadingDirection.RightToLeft,
            EpubFontSize = 20.0
        };

        await _settingsRepo.SaveSettingsAsync(settings);
        var loaded = await _settingsRepo.GetSettingsAsync();

        Assert.Equal(AppThemeMode.Dark, loaded.Theme);
        Assert.Equal(EpubTheme.Sepia, loaded.EpubDefaultTheme);
        Assert.Equal(ReadingDirection.RightToLeft, loaded.MangaDefaultDirection);
        Assert.Equal(20.0, loaded.EpubFontSize);
    }

    [Fact]
    public async Task LibraryBackup_ExportAndImport_WorksReliably()
    {
        var book = new Book
        {
            Id = "backup-1",
            FilePath = "C:\\test\\backup_sample.epub",
            FileName = "backup_sample.epub",
            Title = "Copia de Seguridad Test",
            Format = FormatType.Epub,
            ContentType = ContentType.Book,
            ReadingPosition = 50.0
        };

        await _bookRepo.AddAsync(book);

        string backupFile = Path.Combine(Path.GetTempPath(), $"backup_{Guid.NewGuid():N}.json");
        await _bookRepo.ExportLibraryBackupAsync(backupFile);
        Assert.True(File.Exists(backupFile));

        // Borrar el libro y restaurarlo de la copia
        await _bookRepo.DeleteAsync(book.Id);
        var deleted = await _bookRepo.GetByIdAsync(book.Id);
        Assert.Null(deleted);

        await _bookRepo.ImportLibraryBackupAsync(backupFile);
        var restored = await _bookRepo.GetByIdAsync(book.Id);
        Assert.NotNull(restored);
        Assert.Equal("Copia de Seguridad Test", restored.Title);
        Assert.Equal(50.0, restored.ReadingPosition);

        File.Delete(backupFile);
    }

    public void Dispose()
    {
        if (File.Exists(_testDbPath))
        {
            try { File.Delete(_testDbPath); } catch { /* ignore */ }
        }
    }
}
