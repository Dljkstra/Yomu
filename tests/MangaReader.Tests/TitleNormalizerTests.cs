using MangaReader.Infrastructure.Common;
using Xunit;

namespace MangaReader.Tests;

public class TitleNormalizerTests
{
    [Theory]
    [InlineData("301-310 Black Clover", "black clover")]
    [InlineData("Black_Clover_Cap_305 [Esp]", "black clover")]
    [InlineData("One Piece - Tomo 112 (2024)", "one piece")]
    [InlineData("Ataque.Titanes.Cap.140.espanol", "ataque titanes")]
    [InlineData("Jujutsu Kaisen 001-005", "jujutsu kaisen")]
    public void Normalize_StripsChaptersAndNoise(string input, string expected)
    {
        Assert.Equal(expected, TitleNormalizer.Normalize(input));
    }

    [Fact]
    public void Score_MatchesSeriesAcrossChapterNumbers()
    {
        double score = TitleNormalizer.Score("301-310 Black Clover", "Black Clover");
        Assert.True(score >= 0.9, $"score fue {score}");
    }

    [Fact]
    public void Score_DifferentiatesSimilarSeries()
    {
        double same = TitleNormalizer.Score("Black Clover", "Black Clover");
        double different = TitleNormalizer.Score("Black Clover", "Black Bullet");
        Assert.True(same > different);
        Assert.True(different < 0.5, $"falsa coincidencia puntuada {different}");
    }
}
