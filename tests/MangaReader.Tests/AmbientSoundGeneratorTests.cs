using System.Text;
using MangaReader.Domain.Common;
using Xunit;

namespace MangaReader.Tests;

public class AmbientSoundGeneratorTests
{
    [Fact]
    public void GenerateLoopWav_Off_ReturnsEmpty()
    {
        Assert.Empty(AmbientSoundGenerator.GenerateLoopWav(AmbientPreset.Off));
    }

    [Theory]
    [InlineData(AmbientPreset.Rain)]
    [InlineData(AmbientPreset.Fireplace)]
    [InlineData(AmbientPreset.Forest)]
    [InlineData(AmbientPreset.WarmFocus)]
    public void GenerateLoopWav_AllPresets_ProduceValidSeamlessWav(AmbientPreset preset)
    {
        byte[] wav = AmbientSoundGenerator.GenerateLoopWav(preset, durationSeconds: 2);

        int expectedBytes = 44 + AmbientSoundGenerator.SampleRate * 2 * 2;
        Assert.Equal(expectedBytes, wav.Length);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", Encoding.ASCII.GetString(wav, 8, 4));

        // Verificar que hay señal audible no nula
        bool hasNonZero = false;
        for (int i = 44; i < wav.Length; i += 2)
        {
            if (BitConverter.ToInt16(wav, i) != 0)
            {
                hasNonZero = true;
                break;
            }
        }
        Assert.True(hasNonZero);
    }
}
