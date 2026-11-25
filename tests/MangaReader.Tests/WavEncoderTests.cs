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
    public void EncodePcm16Mono_InvalidSampleRate_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => WavEncoder.EncodePcm16Mono(new float[] { 0.1f }, 0));
    }
}
