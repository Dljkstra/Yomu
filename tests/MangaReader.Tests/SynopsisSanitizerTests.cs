using MangaReader.Domain.Common;
using Xunit;

namespace MangaReader.Tests;

public class SynopsisSanitizerTests
{
    [Fact]
    public void Clean_StripsMarkdownLinksEmphasisAndRules()
    {
        const string raw =
            "Asta cannot use magic.\n\n___\n" +
            "**Official English Volumes:** [VIZ](https://www.viz.com/black-clover)";

        string? cleaned = SynopsisSanitizer.Clean(raw);

        Assert.NotNull(cleaned);
        Assert.DoesNotContain("**", cleaned!);
        Assert.DoesNotContain("___", cleaned);
        Assert.DoesNotContain("](", cleaned);
        Assert.DoesNotContain("https://", cleaned);
        Assert.Contains("Official English Volumes: VIZ", cleaned);
        Assert.Contains("Asta cannot use magic.", cleaned);
    }

    [Fact]
    public void Clean_RemovesHtmlTagsAndEntities()
    {
        string? cleaned = SynopsisSanitizer.Clean("<i>One</i> &amp; <b>Two</b>");
        Assert.Equal("One & Two", cleaned);
    }

    [Fact]
    public void Clean_RemovesPTags_FromEpubDescriptions()
    {
        string raw = "<p>Max Brooks ha dedicado varios años a recorrer el mundo en busca de todos los testimonios</p>";
        string? cleaned = SynopsisSanitizer.Clean(raw);
        Assert.Equal("Max Brooks ha dedicado varios años a recorrer el mundo en busca de todos los testimonios", cleaned);
    }

    [Fact]
    public void Clean_RemovesEntityEncodedPTags_FromEpubDescriptions()
    {
        string raw = "&lt;p&gt;Max Brooks ha dedicado varios años a recorrer el mundo en busca de todos los testimonios&lt;/p&gt;";
        string? cleaned = SynopsisSanitizer.Clean(raw);
        Assert.Equal("Max Brooks ha dedicado varios años a recorrer el mundo en busca de todos los testimonios", cleaned);
    }

    [Fact]
    public void Clean_RemovesUnclosedPTags_FromEpubDescriptions()
    {
        string raw = "<p>Max Brooks ha dedicado varios años a recorrer el mundo...";
        string? cleaned = SynopsisSanitizer.Clean(raw);
        Assert.Equal("Max Brooks ha dedicado varios años a recorrer el mundo...", cleaned);
    }

    [Fact]
    public void Clean_ReturnsNullForBlank()
    {
        Assert.Null(SynopsisSanitizer.Clean("   "));
        Assert.Null(SynopsisSanitizer.Clean(null));
    }

    [Fact]
    public void LooksLikeRawMarkdown_DetectsLeftoversButNotCleanProse()
    {
        Assert.True(SynopsisSanitizer.LooksLikeRawMarkdown("texto con **énfasis** y [enlace](url)"));
        Assert.True(SynopsisSanitizer.LooksLikeRawMarkdown("sinopsis\n___\nesto es crudo"));
        Assert.False(SynopsisSanitizer.LooksLikeRawMarkdown("Sinopsis ya limpia en prosa normal."));
        Assert.False(SynopsisSanitizer.LooksLikeRawMarkdown(null));
        Assert.False(SynopsisSanitizer.LooksLikeRawMarkdown(""));
    }

    [Fact]
    public void Clean_IsIdempotent_WhenAlreadyClean()
    {
        const string prose = "Yuno and Asta seek the same goal.";
        Assert.Equal(prose, SynopsisSanitizer.Clean(prose));
    }
}
