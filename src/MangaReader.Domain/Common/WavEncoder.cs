using System.Text;

namespace MangaReader.Domain.Common;

/// <summary>
/// Codificador ligero de audio PCM 16-bit mono en formato RIFF/WAV en memoria.
/// </summary>
public static class WavEncoder
{
    public static byte[] EncodePcm16Mono(ReadOnlySpan<float> samples, int sampleRate)
    {
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));

        int dataBytes = samples.Length * 2;
        var wav = new byte[44 + dataBytes];

        // RIFF header
        Encoding.ASCII.GetBytes("RIFF", wav.AsSpan(0, 4));
        BitConverter.TryWriteBytes(wav.AsSpan(4, 4), 36 + dataBytes);
        Encoding.ASCII.GetBytes("WAVE", wav.AsSpan(8, 4));

        // fmt chunk
        Encoding.ASCII.GetBytes("fmt ", wav.AsSpan(12, 4));
        BitConverter.TryWriteBytes(wav.AsSpan(16, 4), 16); // Subchunk1Size (PCM)
        BitConverter.TryWriteBytes(wav.AsSpan(20, 2), (short)1); // AudioFormat = 1 (PCM)
        BitConverter.TryWriteBytes(wav.AsSpan(22, 2), (short)1); // NumChannels = 1 (Mono)
        BitConverter.TryWriteBytes(wav.AsSpan(24, 4), sampleRate);
        BitConverter.TryWriteBytes(wav.AsSpan(28, 4), sampleRate * 2); // ByteRate
        BitConverter.TryWriteBytes(wav.AsSpan(32, 2), (short)2); // BlockAlign
        BitConverter.TryWriteBytes(wav.AsSpan(34, 2), (short)16); // BitsPerSample

        // data chunk
        Encoding.ASCII.GetBytes("data", wav.AsSpan(36, 4));
        BitConverter.TryWriteBytes(wav.AsSpan(40, 4), dataBytes);

        int offset = 44;
        for (int i = 0; i < samples.Length; i++)
        {
            float clamped = Math.Clamp(samples[i], -1.0f, 1.0f);
            short pcm = (short)Math.Round(clamped * 32767.0f);
            BitConverter.TryWriteBytes(wav.AsSpan(offset, 2), pcm);
            offset += 2;
        }

        return wav;
    }
}
