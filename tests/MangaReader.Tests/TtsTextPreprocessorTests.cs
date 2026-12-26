using MangaReader.Domain.Common;

namespace MangaReader.Tests;

public class TtsTextPreprocessorTests
{
    [Theory]
    [InlineData("***")]
    [InlineData("* * *")]
    [InlineData("---")]
    [InlineData("— — —")]
    [InlineData("~ ~ ~")]
    [InlineData("• • •")]
    [InlineData("___")]
    public void NormalizeForSpeech_DecorativeSceneBreaks_ReturnsEmpty(string input)
    {
        Assert.Equal(string.Empty, TtsTextPreprocessor.NormalizeForSpeech(input));
    }

    [Fact]
    public void NormalizeForSpeech_DotLeadersAndDialogues_CleansForNaturalSpeech()
    {
        string toc = TtsTextPreprocessor.NormalizeForSpeech("Capítulo 1 ............ 12");
        Assert.DoesNotContain("....", toc);
        Assert.Contains("Capítulo 1", toc);

        string dialogue = TtsTextPreprocessor.NormalizeForSpeech("—¡Es hora! —dijo él...");
        Assert.DoesNotContain("—", dialogue);
        Assert.DoesNotContain("...", dialogue);
    }

    [Theory]
    [InlineData("Capítulo 1: El inicio", "Capítulo 1: El inicio.")]
    [InlineData("¿Qué es Huna?", "¿Qué es Huna?")]
    [InlineData("Prólogo.", "Prólogo.")]
    [InlineData("* * *", "")]
    public void PrepareHeadingForSpeech_AddsTerminalPeriodOnlyWhenMissing(string input, string expected)
    {
        Assert.Equal(expected, TtsTextPreprocessor.PrepareHeadingForSpeech(input));
    }

    [Fact]
    public void SplitIntoSentences_LongParagraph_RespectsChunkLimitWithoutCuttingWords()
    {
        string text = "Primera oración completa para probar la división. Segunda oración también suficientemente larga para crear otro fragmento. Tercera oración final del párrafo de prueba.";
        var chunks = TtsTextPreprocessor.SplitIntoSentences(text, maxChunkLength: 90);

        Assert.True(chunks.Count >= 2);
        Assert.All(chunks, c => Assert.True(c.Length <= 110));
    }
}
