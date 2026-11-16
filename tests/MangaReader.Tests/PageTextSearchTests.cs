using MangaReader.Domain.Common;
using Xunit;

namespace MangaReader.Tests;

public class PageTextSearchTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("naruto", "\"naruto\"")]
    [InlineData("  one   two ", "\"one\" AND \"two\"")]
    [InlineData("Naruto", "\"Naruto\"")]
    public void BuildFtsQuery_QuotingAndJoining_IsCorrect(string? raw, string? expected)
    {
        Assert.Equal(expected, PageTextSearch.BuildFtsQuery(raw));
    }

    [Fact]
    public void BuildFtsQuery_EscapesInternalQuotes()
    {
        // Una comilla interna debe duplicarse para no romper la sintaxis FTS5.
        Assert.Equal("\"\"\"hi\"\"\"", PageTextSearch.BuildFtsQuery("\"hi\""));
    }

    [Fact]
    public void BuildFtsQuery_DeduplicatesTerms()
    {
        Assert.Equal("\"a\" AND \"b\"", PageTextSearch.BuildFtsQuery("a b a"));
    }

    [Theory]
    [InlineData("naruto", "%naruto%")]
    [InlineData("100%", "%100\\%%")]
    [InlineData("a_b", "%a\\_b%")]
    public void BuildLikePattern_WrapsAndEscapes(string raw, string expected)
    {
        Assert.Equal(expected, PageTextSearch.BuildLikePattern(raw));
    }

    [Fact]
    public void FoldedIndexOf_IgnoresCaseAndAccents_ReturnsOriginalRange()
    {
        var (start, end) = PageTextSearch.FoldedIndexOf("Habla Narútó aquí", "naruto");
        Assert.True(start >= 0);
        Assert.Equal("Narútó", "Habla Narútó aquí".Substring(start, end - start));
    }

    [Fact]
    public void FoldedIndexOf_NotFound_ReturnsNegative()
    {
        var (start, _) = PageTextSearch.FoldedIndexOf("nada que ver", "zzz");
        Assert.Equal(-1, start);
    }

    [Fact]
    public void MakeSnippet_HighlightsMatchIgnoringAccents()
    {
        string text = "En este capítulo aparece Narútó combatiendo.";
        string snippet = PageTextSearch.MakeSnippet(text, "naruto", radius: 20);
        Assert.Contains("<b>Narútó</b>", snippet);
    }

    [Fact]
    public void MakeSnippet_EmptyQuery_ReturnsText()
    {
        Assert.Equal("hola", PageTextSearch.MakeSnippet("hola", ""));
    }

    [Fact]
    public void MakeSnippet_LongText_AddsEllipsis()
    {
        string text = new string('x', 300) + "AGUJA" + new string('y', 300);
        string snippet = PageTextSearch.MakeSnippet(text, "aguja", radius: 10);
        Assert.Contains("<b>AGUJA</b>", snippet);
        Assert.StartsWith("…", snippet);
        Assert.EndsWith("…", snippet);
    }
}
