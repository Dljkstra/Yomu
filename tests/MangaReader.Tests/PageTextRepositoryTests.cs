using MangaReader.Domain.Models;
using MangaReader.Infrastructure.Data;
using Xunit;

namespace MangaReader.Tests;

public class PageTextRepositoryTests : IDisposable
{
    private readonly string _dbPath;
    private readonly SqliteDatabaseContext _context;
    private readonly SqliteBookRepository _books;
    private readonly SqlitePageTextRepository _pageText;

    public PageTextRepositoryTests()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"pagetext_{Guid.NewGuid():N}.db");
        _context = new SqliteDatabaseContext(_dbPath);
        _books = new SqliteBookRepository(_context);
        _pageText = new SqlitePageTextRepository(_context);
    }

    private async Task<Book> AddBookAsync(string id, ContentType type)
    {
        var book = new Book
        {
            Id = id,
            FilePath = $"C:\\test\\{id}.cbz",
            FileName = $"{id}.cbz",
            Title = id,
            Format = FormatType.Cbz,
            ContentType = type
        };
        await _books.AddAsync(book);
        return book;
    }

    private Task IndexAsync(string bookId, int page, string text, string lang = "es-ES") =>
        _pageText.UpsertPageAsync(new PageTextRecord
        {
            BookId = bookId,
            PageIndex = page,
            Lang = lang,
            Text = text
        });

    [Fact]
    public async Task Upsert_ThenSearch_FindsRightPage()
    {
        await AddBookAsync("m1", ContentType.Manga);
        await IndexAsync("m1", 5, "El ninja Naruto ataca con un rasengan");

        var hits = await _pageText.SearchAsync("naruto", ContentType.Manga);

        var hit = Assert.Single(hits);
        Assert.Equal("m1", hit.BookId);
        Assert.Equal(5, hit.PageIndex);
    }

    [Fact]
    public async Task Search_RespectsContentTypeScope()
    {
        await AddBookAsync("m1", ContentType.Manga);
        await AddBookAsync("b1", ContentType.Book);
        await IndexAsync("m1", 1, "capitulo con la palabra clave");

        var mangaHits = await _pageText.SearchAsync("clave", ContentType.Manga);
        var bookHits = await _pageText.SearchAsync("clave", ContentType.Book);

        Assert.Single(mangaHits);
        Assert.Empty(bookHits);
    }

    [Fact]
    public async Task SearchInBook_OnlyReturnsThatBook()
    {
        await AddBookAsync("m1", ContentType.Manga);
        await AddBookAsync("m2", ContentType.Manga);
        await IndexAsync("m1", 3, "tema compartido dragon");
        await IndexAsync("m2", 9, "tema compartido dragon");

        var hits = await _pageText.SearchInBookAsync("m1", "dragon");

        var hit = Assert.Single(hits);
        Assert.Equal("m1", hit.BookId);
        Assert.Equal(3, hit.PageIndex);
    }

    [Fact]
    public async Task HasPage_IsLanguageSensitive()
    {
        await AddBookAsync("m1", ContentType.Manga);
        await IndexAsync("m1", 2, "hola", lang: "es-ES");

        Assert.True(await _pageText.HasPageAsync("m1", 2, "es-ES"));
        Assert.False(await _pageText.HasPageAsync("m1", 2, "en-US"));
        Assert.False(await _pageText.HasPageAsync("m1", 99, "es-ES"));
    }

    [Fact]
    public async Task State_RoundTrips()
    {
        await AddBookAsync("m1", ContentType.Manga);
        await _pageText.SaveStateAsync(new OcrBookState
        {
            BookId = "m1",
            Lang = "es-ES",
            TotalPages = 40,
            IndexedPages = 12,
            Status = OcrIndexStatus.InProgress
        });

        var state = await _pageText.GetStateAsync("m1");
        Assert.NotNull(state);
        Assert.Equal(40, state.TotalPages);
        Assert.Equal(12, state.IndexedPages);
        Assert.Equal(OcrIndexStatus.InProgress, state.Status);
    }

    [Fact]
    public async Task ClearBook_RemovesEverything()
    {
        await AddBookAsync("m1", ContentType.Manga);
        await IndexAsync("m1", 1, "texto a borrar");

        await _pageText.ClearBookAsync("m1");

        Assert.Empty(await _pageText.SearchInBookAsync("m1", "borrar"));
        Assert.Null(await _pageText.GetStateAsync("m1"));
    }

    [Fact]
    public async Task DeleteBook_CascadesContent()
    {
        var book = await AddBookAsync("m1", ContentType.Manga);
        await IndexAsync("m1", 1, "palabra fantasma");

        await _books.DeleteAsync(book.Id);

        // Aunque quedaran restos en el índice FTS, el JOIN con Books desaparece.
        Assert.Empty(await _pageText.SearchAsync("fantasma", ContentType.Manga));
    }

    public void Dispose()
    {
        try { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); } catch { /* noop */ }
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
    }
}
