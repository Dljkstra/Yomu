namespace MangaReader.Domain.Common;

public enum AmbientPreset
{
    Off = 0,
    Rain = 1,
    Fireplace = 2,
    Forest = 3,
    WarmFocus = 4
}

/// <summary>
/// Generador procedural 100% offline de paisajes sonoros en bucle sin cortes
/// (sin archivos externos ni descargas). Usa ruido rosa/marrón filtrado y cross-fade circular.
/// </summary>
public static class AmbientSoundGenerator
{
    public const int SampleRate = 22050;

    public static byte[] GenerateLoopWav(AmbientPreset preset, int durationSeconds = 8, int seed = 42)
    {
        if (preset == AmbientPreset.Off || durationSeconds <= 0)
            return Array.Empty<byte>();

        int totalSamples = SampleRate * durationSeconds;
        int fadeSamples = SampleRate / 2; // 0.5 s de cross-fade circular
        int rawSamples = totalSamples + fadeSamples;

        var raw = new float[rawSamples];
        var rng = new Random(seed);

        switch (preset)
        {
            case AmbientPreset.Rain:
                FillRain(raw, rng);
                break;
            case AmbientPreset.Fireplace:
                FillFireplace(raw, rng);
                break;
            case AmbientPreset.Forest:
                FillForest(raw, rng);
                break;
            case AmbientPreset.WarmFocus:
                FillWarmFocus(raw, rng);
                break;
        }

        // Cross-fade circular para bucle 100% continuo sin clics
        var looped = new float[totalSamples];
        for (int i = 0; i < totalSamples; i++)
        {
            if (i < fadeSamples)
            {
                float t = (float)i / fadeSamples;
                // Equal-power cross-fade
                float gainIn = MathF.Sin(t * MathF.PI * 0.5f);
                float gainOut = MathF.Cos(t * MathF.PI * 0.5f);
                looped[i] = raw[i] * gainIn + raw[totalSamples + i] * gainOut;
            }
            else
            {
                looped[i] = raw[i];
            }
        }

        return WavEncoder.EncodePcm16Mono(looped, SampleRate, trimSilence: false, trailingSilenceMs: 0);
    }

    private static void FillRain(float[] buf, Random rng)
    {
        // Ruido rosa (filtro Voss-McCartney de 3 polos) + goteo suave disperso
        float b0 = 0, b1 = 0, b2 = 0, lp = 0;
        for (int i = 0; i < buf.Length; i++)
        {
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            b0 = 0.99765f * b0 + white * 0.0990460f;
            b1 = 0.96300f * b1 + white * 0.2965164f;
            b2 = 0.57000f * b2 + white * 1.0526913f;
            float pink = (b0 + b1 + b2 + white * 0.1848f) * 0.14f;

            // Suavizar agudos metálicos
            lp += 0.35f * (pink - lp);
            buf[i] = lp;
        }

        // Gotas suaves ocasionales
        int dropCount = buf.Length / (SampleRate / 6);
        for (int d = 0; d < dropCount; d++)
        {
            int start = rng.Next(0, Math.Max(1, buf.Length - 800));
            float freq = 900f + (float)rng.NextDouble() * 1400f;
            float amp = 0.04f + (float)rng.NextDouble() * 0.05f;
            int len = Math.Min(650, buf.Length - start);
            for (int k = 0; k < len; k++)
            {
                float env = MathF.Exp(-k / 95f);
                buf[start + k] += MathF.Sin(2f * MathF.PI * freq * k / SampleRate) * env * amp;
            }
        }
    }

    private static void FillFireplace(float[] buf, Random rng)
    {
        // Base grave cálida (ruido marrón muy filtrado)
        float brown = 0, lp = 0;
        for (int i = 0; i < buf.Length; i++)
        {
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            brown = (brown + 0.02f * white) / 1.02f;
            lp += 0.08f * (brown * 2.6f - lp);
            buf[i] = lp;
        }

        // Crepitar orgánico de leña
        int crackles = buf.Length / (SampleRate / 4);
        for (int c = 0; c < crackles; c++)
        {
            int start = rng.Next(0, Math.Max(1, buf.Length - 400));
            float amp = 0.12f + (float)rng.NextDouble() * 0.22f;
            int len = Math.Min(180 + rng.Next(120), buf.Length - start);
            float prev = 0;
            for (int k = 0; k < len; k++)
            {
                float env = MathF.Exp(-k / 24f);
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Paso banda simple para timbre de madera
                float pop = n - prev * 0.7f;
                prev = n;
                buf[start + k] += pop * env * amp;
            }
        }
    }

    private static void FillForest(float[] buf, Random rng)
    {
        // Brisa entre hojas con modulación LFO lenta (oleadas de viento)
        float b0 = 0, b1 = 0, lp = 0;
        for (int i = 0; i < buf.Length; i++)
        {
            float t = (float)i / SampleRate;
            float swell = 0.45f + 0.35f * MathF.Sin(2f * MathF.PI * 0.125f * t)
                                + 0.20f * MathF.Sin(2f * MathF.PI * 0.25f * t + 1.1f);
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            b0 = 0.995f * b0 + white * 0.08f;
            b1 = 0.94f * b1 + white * 0.22f;
            float air = (b0 + b1) * 0.22f;
            lp += (0.12f + 0.15f * swell) * (air - lp);
            buf[i] = lp * (0.55f + 0.45f * swell);
        }
    }

    private static void FillWarmFocus(float[] buf, Random rng)
    {
        // Ruido marrón ultra suave ideal para lectura prolongada
        float brown = 0, lp = 0;
        for (int i = 0; i < buf.Length; i++)
        {
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            brown = (brown + 0.025f * white) / 1.025f;
            lp += 0.18f * (brown * 2.2f - lp);
            buf[i] = lp;
        }
    }
}
