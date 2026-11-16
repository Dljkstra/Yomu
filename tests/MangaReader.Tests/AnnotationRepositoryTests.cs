using MangaReader.Domain.Models;
using MangaReader.Infrastructure.Data;
using Xunit;

namespace MangaReader.Tests;

public class AnnotationRepositoryTests : IDisposable
{
    private readonly string _testDbPath;
    private readonly SqliteDatabaseContext _context;
    private readonly SqliteBookRepository _bookRepo;
    private readonly SqliteAnnotationRepository _annotationRepo;

    public AnnotationRepositoryTests()
    {
        _testDbPath = Path.Combine(Path.GetTempPath(), $"test_annotations_{Guid.NewGuid():N}.db");
        _context = new SqliteDatabaseContext(_testDbPath);
        _bookRepo = new SqliteBookRepository(_context);
        _annotationRepo = new SqliteAnnotationRepository(_context);
    }

    private async Task<Book> NewBookAsync(string id)
    {
        var book = new Book
        {
            Id = id,
            FilePath = $"C:\\test\\{id}.epub",
            FileName = $"{id}.epub",
            Title = "Libro de prueba",
            Format = FormatType.Epub,
            ContentType = ContentType.Book
        };
        await _bookRepo.AddAsync(book);
        return book;
    }

    private static Annotation MakeAnnotation(string bookId, string chapterId, string text, string? color = null, string? note = null)
        => new()
        {
            BookId = bookId,
            ChapterId = chapterId,
            ChapterTitle = "Capítulo 1",
            Text = text,
            ColorKey = color,
            Note = note,
            Locator = new AnnotationLocator
            {
                Blocks = { new LocatorBlock { Pidx = 3, Start = 10, End = 25, T = text } },
                Text = text,
                Prefix = "ante",
                Suffix = "despues"
            }.ToJson()
        };

    [Fact]
    public async Task Add_ThenGetForBook_ReturnsStoredAnnotation()
    {
        var book = await NewBookAsync("book-a1");
        var a = MakeAnnotation(book.Id, "ch-1", "un fragmento citado", color: "yellow");

        await _annotationRepo.AddAsync(a);

        var all = await _annotationRepo.GetForBookAsync(book.Id);
        Assert.Single(all);

        var loaded = all[0];
        Assert.Equal(a.Id, loaded.Id);
        Assert.Equal("un fragmento citado", loaded.Text);
        Assert.Equal("yellow", loaded.ColorKey);
        Assert.True(loaded.IsHighlight);
        Assert.NotNull(loaded.Locator);

        var byId = await _annotationRepo.GetByIdAsync(a.Id);
        Assert.NotNull(byId);
        Assert.Equal(book.Id, byId!.BookId);
    }

    [Fact]
    public async Task GetForBook_OrdersByCreatedAtAscending()
    {
        var book = await NewBookAsync("book-a2");
        var older = MakeAnnotation(book.Id, "ch-1", "primero");
        older.CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var newer = MakeAnnotation(book.Id, "ch-1", "despues");
        newer.CreatedAt = new DateTime(2024, 6, 1, 0, 0, 0, DateTimeKind.Utc);

        // Insertar al reves para verificar que el orden lo fija CreatedAt
        await _annotationRepo.AddAsync(newer);
        await _annotationRepo.AddAsync(older);

        var all = await _annotationRepo.GetForBookAsync(book.Id);
        Assert.Equal(2, all.Count);
        Assert.Equal("primero", all[0].Text);
        Assert.Equal("despues", all[1].Text);
    }

    [Fact]
    public async Task GetForChapter_FiltersByChapter()
    {
        var book = await NewBookAsync("book-a3");
        await _annotationRepo.AddAsync(MakeAnnotation(book.Id, "ch-1", "del cap 1"));
        await _annotationRepo.AddAsync(MakeAnnotation(book.Id, "ch-2", "del cap 2"));
        await _annotationRepo.AddAsync(MakeAnnotation(book.Id, "ch-2", "tambien cap 2"));

        var ch2 = await _annotationRepo.GetForChapterAsync(book.Id, "ch-2");
        Assert.Equal(2, ch2.Count);
        Assert.All(ch2, a => Assert.Equal("ch-2", a.ChapterId));
    }

    [Fact]
    public async Task Update_ChangesNoteAndColor()
    {
        var book = await NewBookAsync("book-a4");
        var a = MakeAnnotation(book.Id, "ch-1", "texto original", color: "blue");
        await _annotationRepo.AddAsync(a);

        a.Note = "una nota nueva";
        a.ColorKey = "green";
        await _annotationRepo.UpdateAsync(a);

        var loaded = await _annotationRepo.GetByIdAsync(a.Id);
        Assert.NotNull(loaded);
        Assert.Equal("una nota nueva", loaded!.Note);
        Assert.Equal("green", loaded.ColorKey);
    }

    [Fact]
    public async Task Delete_RemovesAnnotation()
    {
        var book = await NewBookAsync("book-a5");
        var a = MakeAnnotation(book.Id, "ch-1", "a eliminar");
        await _annotationRepo.AddAsync(a);

        await _annotationRepo.DeleteAsync(a.Id);

        Assert.Null(await _annotationRepo.GetByIdAsync(a.Id));
        Assert.Empty(await _annotationRepo.GetForBookAsync(book.Id));
    }

    [Fact]
    public async Task DeletingBook_CascadesAnnotations()
    {
        var book = await NewBookAsync("book-a6");
        await _annotationRepo.AddAsync(MakeAnnotation(book.Id, "ch-1", "cita 1", color: "pink"));
        await _annotationRepo.AddAsync(MakeAnnotation(book.Id, "ch-1", "cita 2"));

        Assert.Equal(2, (await _annotationRepo.GetForBookAsync(book.Id)).Count);

        await _bookRepo.DeleteAsync(book.Id);

        Assert.Empty(await _annotationRepo.GetForBookAsync(book.Id));
    }

    [Fact]
    public void Locator_RoundTripsThroughJson()
    {
        var loc = new AnnotationLocator
        {
            Blocks =
            {
                new LocatorBlock { Pidx = 0, Start = 5, End = 20, T = "hola" },
                new LocatorBlock { Pidx = 1, Start = 0, End = 12, T = "mundo" }
            },
            Text = "hola mundo",
            Prefix = "prev",
            Suffix = "next"
        };

        string json = loc.ToJson();
        var parsed = AnnotationLocator.Parse(json);

        Assert.NotNull(parsed);
        Assert.Equal(2, parsed!.Blocks.Count);
        Assert.Equal(0, parsed.Blocks[0].Pidx);
        Assert.Equal(5, parsed.Blocks[0].Start);
        Assert.Equal(20, parsed.Blocks[0].End);
        Assert.Equal("hola", parsed.Blocks[0].T);
        Assert.Equal(1, parsed.Blocks[1].Pidx);
        Assert.Equal("hola mundo", parsed.Text);
        Assert.Equal("prev", parsed.Prefix);
        Assert.Equal("next", parsed.Suffix);
    }

    [Fact]
    public void ParseLocator_NullOrInvalid_ReturnsNull()
    {
        Assert.Null(AnnotationLocator.Parse(null));
        Assert.Null(AnnotationLocator.Parse("   "));
        Assert.Null(AnnotationLocator.Parse("{ no es json }"));
    }

    [Fact]
    public void IsHighlight_DependsOnColorKey()
    {
        Assert.True(new Annotation { ColorKey = "yellow" }.IsHighlight);
        Assert.False(new Annotation { ColorKey = null }.IsHighlight);
        Assert.False(new Annotation { ColorKey = "   " }.IsHighlight);
    }

    public void Dispose()
    {
        if (File.Exists(_testDbPath))
        {
            try { File.Delete(_testDbPath); } catch { /* ignore */ }
        }
    }
}
