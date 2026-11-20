using MangaReader.Domain.Models;
using MangaReader.Infrastructure.Data;
using Xunit;

namespace MangaReader.Tests;

public class BookmarkRepositoryTests : IDisposable
{
    private readonly string _testDbPath;
    private readonly SqliteDatabaseContext _context;
    private readonly SqliteBookmarkRepository _repo;
    private readonly SqliteBookRepository _bookRepo;

    public BookmarkRepositoryTests()
    {
        _testDbPath = Path.Combine(Path.GetTempPath(), $"test_bookmarks_{Guid.NewGuid():N}.db");
        _context = new SqliteDatabaseContext(_testDbPath);
        _repo = new SqliteBookmarkRepository(_context);
        _bookRepo = new SqliteBookRepository(_context);
    }

    private async Task SeedBookAsync(string id)
    {
        await _bookRepo.AddAsync(new Book
        {
            Id = id,
            FilePath = $"C:\\test\\{id}.cbz",
            FileName = $"{id}.cbz",
            Title = $"Book {id}",
            Format = FormatType.Cbz,
            ContentType = ContentType.Manga
        });
    }

    [Fact]
    public async Task AddAndGetBookmarks_ReturnsOrderedList()
    {
        await SeedBookAsync("book-1");
        await SeedBookAsync("book-2");

        var b1 = new Bookmark { BookId = "book-1", PageNumber = 10, Note = "Nota 10" };
        var b2 = new Bookmark { BookId = "book-1", PageNumber = 3, Note = "Nota 3" };
        var b3 = new Bookmark { BookId = "book-2", PageNumber = 5 };

        await _repo.AddAsync(b1);
        await _repo.AddAsync(b2);
        await _repo.AddAsync(b3);

        var list = await _repo.GetForBookAsync("book-1");
        Assert.Equal(2, list.Count);
        Assert.Equal(3, list[0].PageNumber);
        Assert.Equal(10, list[1].PageNumber);
    }

    [Fact]
    public async Task ToggleBookmark_AddsAndRemoves()
    {
        await SeedBookAsync("book-1");

        bool state1 = await _repo.ToggleBookmarkAsync("book-1", 5);
        Assert.True(state1);
        Assert.True(await _repo.IsBookmarkedAsync("book-1", 5));

        bool state2 = await _repo.ToggleBookmarkAsync("book-1", 5);
        Assert.False(state2);
        Assert.False(await _repo.IsBookmarkedAsync("book-1", 5));
    }

    [Fact]
    public async Task DeleteBookmark_RemovesById()
    {
        await SeedBookAsync("book-1");

        var b = new Bookmark { BookId = "book-1", PageNumber = 12 };
        await _repo.AddAsync(b);

        var list = await _repo.GetForBookAsync("book-1");
        Assert.Single(list);

        await _repo.DeleteAsync(list[0].Id);
        var remaining = await _repo.GetForBookAsync("book-1");
        Assert.Empty(remaining);
    }

    [Fact]
    public async Task AddOrUpdate_CreatesAndUpdatesNote()
    {
        await SeedBookAsync("book-1");

        await _repo.AddOrUpdateAsync("book-1", 7, "Nota Inicial");
        var list1 = await _repo.GetForBookAsync("book-1");
        Assert.Single(list1);
        Assert.Equal("Nota Inicial", list1[0].Note);
        Assert.Equal("Pág. 7 — Nota Inicial", list1[0].DisplayText);

        await _repo.AddOrUpdateAsync("book-1", 7, "Nota Modificada");
        var list2 = await _repo.GetForBookAsync("book-1");
        Assert.Single(list2);
        Assert.Equal("Nota Modificada", list2[0].Note);
        Assert.Equal("Pág. 7 — Nota Modificada", list2[0].DisplayText);
    }

    public void Dispose()
    {
        try
        {
            if (File.Exists(_testDbPath)) File.Delete(_testDbPath);
        }
        catch { }
    }
}
