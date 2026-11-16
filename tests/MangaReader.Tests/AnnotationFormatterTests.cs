using MangaReader.Domain.Common;
using MangaReader.Domain.Models;
using Xunit;

namespace MangaReader.Tests;

public class AnnotationFormatterTests
{
    private static Annotation Ann(string text, string chapterTitle = "Cap. 1", string? color = null,
        string? note = null, DateTime? created = null, string chapterId = "ch1") => new()
    {
        Text = text,
        ChapterTitle = chapterTitle,
        ChapterId = chapterId,
        ColorKey = color,
        Note = note,
        CreatedAt = created ?? new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)
    };

    [Fact]
    public void FormatCitation_WithChapter_IncludesTitleAndChapter()
    {
        var a = Ann("  un fragmento  ", chapterTitle: "Capítulo 3");
        string result = AnnotationFormatter.FormatCitation(a, "Dune");

        Assert.Equal("> \"un fragmento\" — Dune, Capítulo 3", result);
    }

    [Fact]
    public void FormatCitation_WithoutChapter_OmitsChapterSegment()
    {
        var a = Ann("cita suelta", chapterTitle: null!);
        string result = AnnotationFormatter.FormatCitation(a, "Martiano");

        Assert.Equal("> \"cita suelta\" — Martiano", result);
    }

    [Fact]
    public void FormatCitation_WithNote_AppendsNoteBlock()
    {
        var a = Ann("texto citado", note: "  mi reflexión  ");
        string result = AnnotationFormatter.FormatCitation(a, "Libro");

        Assert.Equal("> \"texto citado\" — Libro, Cap. 1\n\nNota: mi reflexión", result);
    }

    [Fact]
    public void BuildMarkdown_HeaderAndAuthor()
    {
        string md = AnnotationFormatter.BuildMarkdown("Dune", "Frank Herbert", new List<Annotation>());

        Assert.StartsWith("# Anotaciones de Dune", md);
        Assert.Contains("_Frank Herbert_", md);
    }

    [Fact]
    public void BuildMarkdown_GroupsByChapterAndRendersColorAndNote()
    {
        var annotations = new List<Annotation>
        {
            Ann("primera", chapterTitle: "Cap. A", color: "yellow", created: new DateTime(2024, 1, 5, 0, 0, 0, DateTimeKind.Utc)),
            Ann("segunda", chapterTitle: "Cap. B", note: "ojo", created: new DateTime(2024, 1, 2, 0, 0, 0, DateTimeKind.Utc)),
            Ann("tercera", chapterTitle: "Cap. A", created: new DateTime(2024, 1, 9, 0, 0, 0, DateTimeKind.Utc)),
        };

        string md = AnnotationFormatter.BuildMarkdown("Libro", null, annotations);

        // Cap. B va primero (su primera anotacion es la mas antigua: 02-ene)
        int idxB = md.IndexOf("## Cap. B", StringComparison.Ordinal);
        int idxA = md.IndexOf("## Cap. A", StringComparison.Ordinal);
        Assert.True(idxB >= 0 && idxA > idxB, "los capitulos deben ordenarse por fecha de primera anotacion");

        Assert.Contains("> _Resaltado (yellow)_", md);
        Assert.Contains("> Nota: ojo", md);
        Assert.Contains("> \"primera\"", md);
        Assert.Contains("> \"tercera\"", md);
        // El autor ausente no debe imprimir la linea de firma
        Assert.DoesNotContain("__", md);
    }

    [Fact]
    public void BuildMarkdown_WithinChapterOrdersByCreatedAt()
    {
        var annotations = new List<Annotation>
        {
            Ann("despues", chapterTitle: "Unico", created: new DateTime(2024, 3, 1, 0, 0, 0, DateTimeKind.Utc)),
            Ann("antes", chapterTitle: "Unico", created: new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
        };

        string md = AnnotationFormatter.BuildMarkdown("Libro", null, annotations);

        Assert.True(md.IndexOf("> \"antes\"", StringComparison.Ordinal)
                    < md.IndexOf("> \"despues\"", StringComparison.Ordinal));
    }
}
