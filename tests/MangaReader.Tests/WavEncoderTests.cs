using System.Text;
using MangaReader.Domain.Common;
using Xunit;

namespace MangaReader.Tests;

public class WavEncoderTests
{
    [Fact]
    public void EncodePcm16Mono_WritesValidRiffHeaderAndClampsSamples()
    {
        float[] samples = { 0.0f, 1.0f, -1.0f, 2.5f, -3.0f };
        byte[] wav = WavEncoder.EncodePcm16Mono(samples, 22050);

        Assert.Equal(44 + samples.Length * 2, wav.Length);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", Encoding.ASCII.GetString(wav, 8, 4));
        Assert.Equal("fmt ", Encoding.ASCII.GetString(wav, 12, 4));
        Assert.Equal("data", Encoding.ASCII.GetString(wav, 36, 4));

        Assert.Equal(22050, BitConverter.ToInt32(wav, 24)); // sample rate
        Assert.Equal((short)1, BitConverter.ToInt16(wav, 22)); // mono
        Assert.Equal((short)16, BitConverter.ToInt16(wav, 34)); // 16-bit

        // Sample 0 = 0
        Assert.Equal((short)0, BitConverter.ToInt16(wav, 44));
        // Sample 1 = 32767
        Assert.Equal((short)32767, BitConverter.ToInt16(wav, 46));
        // Sample 2 = -32767
        Assert.Equal((short)-32767, BitConverter.ToInt16(wav, 48));
        // Sample 3 clamped to 32767
        Assert.Equal((short)32767, BitConverter.ToInt16(wav, 50));
        // Sample 4 clamped to -32767
        Assert.Equal((short)-32767, BitConverter.ToInt16(wav, 52));
    }

    [Fact]
    public void EncodePcm16Mono_TrimsLeadingAndTrailingSilence()
    {
        var samples = new float[20000];
        // Poner señal real solo en el centro (10000..10500)
        for (int i = 10000; i < 10500; i++) samples[i] = 0.5f;

        byte[] trimmed = WavEncoder.EncodePcm16Mono(samples, 22050, trimSilence: true);
        byte[] untrimmed = WavEncoder.EncodePcm16Mono(samples, 22050, trimSilence: false);

        Assert.True(trimmed.Length < untrimmed.Length);
    }

    [Fact]
    public void TtsTextPreprocessor_NormalizesSpanishDialogueAndSplitsSentences()
    {
        string raw = "—Es hora de volver a casa, amigo —dijo. <<Tenemos un problema...>> ¿Vamos?";
        string normalized = TtsTextPreprocessor.NormalizeForSpeech(raw);

        Assert.DoesNotContain("—", normalized);
        Assert.DoesNotContain("<<", normalized);
        Assert.DoesNotContain(">>", normalized);
        Assert.DoesNotContain("...", normalized);

        // Párrafo corto (<= 260 chars) se mantiene unido para prosodia continua
        var shortChunks = TtsTextPreprocessor.SplitIntoSentences(normalized);
        Assert.Single(shortChunks);

        // Párrafo largo (> 100 chars con límite 100) se divide solo en límites de oración, nunca en comas
        string longText = "Mientras saboreaba el último caramelo rojo, observé cómo Léane se alejaba calle abajo. Poco después, me giré lentamente e intenté caminar hacia Adam y Ryder.";
        var longChunks = TtsTextPreprocessor.SplitIntoSentences(longText, maxChunkLength: 100);
        Assert.Equal(2, longChunks.Count);
        Assert.EndsWith(".", longChunks[0]);
        Assert.EndsWith(".", longChunks[1]);
    }

    [Fact]
    public void EncodePcm16Mono_InvalidSampleRate_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => WavEncoder.EncodePcm16Mono(new float[] { 0.1f }, 0));
    }
}
