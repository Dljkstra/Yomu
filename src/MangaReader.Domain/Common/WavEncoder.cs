using System.Text;

namespace MangaReader.Domain.Common;

/// <summary>
/// Codificador ligero de audio PCM 16-bit mono en formato RIFF/WAV en memoria.
/// </summary>
public static class WavEncoder
{
    public static byte[] EncodePcm16Bytes(ReadOnlySpan<float> samples, int sampleRate, bool trimSilence = true, int trailingSilenceMs = 0)
    {
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));

        ReadOnlySpan<float> slice = trimSilence ? TrimEdges(samples, sampleRate) : samples;
        int extraSilenceSamples = trailingSilenceMs > 0 ? (int)((long)sampleRate * trailingSilenceMs / 1000) : 0;
        int totalSamples = slice.Length + extraSilenceSamples;
        var pcm = new byte[totalSamples * 2];

        int offset = 0;
        for (int i = 0; i < slice.Length; i++)
        {
            float clamped = Math.Clamp(slice[i], -1.0f, 1.0f);
            short val = (short)Math.Round(clamped * 32767.0f);
            BitConverter.TryWriteBytes(pcm.AsSpan(offset, 2), val);
            offset += 2;
        }
        return pcm;
    }

    public static byte[] EncodePcm16Mono(ReadOnlySpan<float> samples, int sampleRate, bool trimSilence = true, int trailingSilenceMs = 0)
    {
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));

        ReadOnlySpan<float> slice = trimSilence ? TrimEdges(samples, sampleRate) : samples;
        int extraSilenceSamples = trailingSilenceMs > 0 ? (int)((long)sampleRate * trailingSilenceMs / 1000) : 0;
        int totalSamples = slice.Length + extraSilenceSamples;
        int dataBytes = totalSamples * 2;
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
        for (int i = 0; i < slice.Length; i++)
        {
            float clamped = Math.Clamp(slice[i], -1.0f, 1.0f);
            short pcm = (short)Math.Round(clamped * 32767.0f);
            BitConverter.TryWriteBytes(wav.AsSpan(offset, 2), pcm);
            offset += 2;
        }
        // Los bytes restantes (extraSilenceSamples * 2) ya están inicializados en 0 (silencio puro)

        return wav;
    }

    private static ReadOnlySpan<float> TrimEdges(ReadOnlySpan<float> samples, int sampleRate)
    {
        if (samples.Length == 0) return samples;
        const float threshold = 0.0025f;
        int pad = Math.Max(0, sampleRate / 40); // ~25 ms de margen natural

        int first = 0;
        while (first < samples.Length && Math.Abs(samples[first]) < threshold)
            first++;

        if (first >= samples.Length)
            return samples[..Math.Min(samples.Length, pad)];

        int last = samples.Length - 1;
        while (last > first && Math.Abs(samples[last]) < threshold)
            last--;

        int start = Math.Max(0, first - pad);
        int end = Math.Min(samples.Length - 1, last + pad);
        return samples.Slice(start, end - start + 1);
    }
}
