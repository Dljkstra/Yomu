using MangaReader.Domain.Common;
using MangaReader.Domain.Interfaces;

namespace MangaReader.Tests;

/// <summary>Cubre la resolución de títulos legibles de capítulo (TOC > nombre limpio > "Capítulo N").</summary>
public class EpubChapterTitleResolverTests
{
    private static (IReadOnlyDictionary<string, string> byPath, IReadOnlyDictionary<string, string> byName) Empty()
        => (new Dictionary<string, string>(), new Dictionary<string, string>());

    [Theory]
    [InlineData("El_piscoanalista_split_007.html", "El piscoanalista split 007")]
    [InlineData("OEBPS/Chapter-01.xhtml", "Chapter 01")]
    [InlineData("text/capitulo_iv.htm", "Capitulo iv")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void CleanFileName_DerivesReadableName(string? raw, string expected)
        => Assert.Equal(expected, EpubChapterTitleResolver.CleanFileName(raw));

    [Fact]
    public void Resolve_PrefersTocTitleByExactPath()
    {
        var byPath = new Dictionary<string, string> { ["OEBPS/c01.xhtml"] = "El principio" };
        var byName = new Dictionary<string, string> { ["c01.xhtml"] = "El principio" };
        var title = EpubChapterTitleResolver.Resolve("OEBPS/c01.xhtml", "c01", byPath, byName, 0);
        Assert.Equal("El principio", title);
    }

    [Fact]
    public void Resolve_FallsBackToNameMapWhenPathDiffers()
    {
        var byPath = new Dictionary<string, string>();
        var byName = new Dictionary<string, string> { ["c02.xhtml"] = "Nudo" };
        var title = EpubChapterTitleResolver.Resolve("content/c02.xhtml", "c02", byPath, byName, 1);
        Assert.Equal("Nudo", title);
    }

    [Fact]
    public void Resolve_UsesCleanedFileNameWhenNoTocEntry()
    {
        var (byPath, byName) = Empty();
        var title = EpubChapterTitleResolver.Resolve("OEBPS/El_libro_split_007.html", "El_libro_split_007", byPath, byName, 6);
        Assert.Equal("El libro split 007", title);
    }

    [Fact]
    public void Resolve_LastResortIsChapterNumber()
    {
        var (byPath, byName) = Empty();
        var title = EpubChapterTitleResolver.Resolve(null, null, byPath, byName, 2);
        Assert.Equal("Capítulo 3", title);
    }

    [Fact]
    public void Collect_FlattensNestedTocLevels()
    {
        var root = new EpubTocItem
        {
            Title = "Parte I",
            ContentFileName = "part1.xhtml",
            Children =
            {
                new EpubTocItem { Title = "Capítulo 1", ContentFileName = "c01.xhtml" }
            }
        };
        var byPath = new Dictionary<string, string>();
        var byName = new Dictionary<string, string>();
        EpubChapterTitleResolver.Collect(root, byPath, byName);

        Assert.Equal("Parte I", byPath["part1.xhtml"]);
        Assert.Equal("Capítulo 1", byPath["c01.xhtml"]);
        Assert.Equal("Capítulo 1", byName["c01.xhtml"]);
    }
}
