using System.Runtime.InteropServices.WindowsRuntime;
using MangaReader.Domain.Models;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace MangaReader.UI.Services;

public static class MangaImageFilterService
{
    public static async Task<ImageSource?> ProcessImageAsync(byte[] bytes, MangaImageFilter filter, CancellationToken token = default)
    {
        if (bytes == null || bytes.Length == 0) return null;

        if (filter == MangaImageFilter.None)
        {
            var bitmap = new BitmapImage();
            using var stream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(stream))
            {
                writer.WriteBytes(bytes);
                await writer.StoreAsync();
                await writer.FlushAsync();
                writer.DetachStream();
            }
            stream.Seek(0);
            await bitmap.SetSourceAsync(stream);
            return bitmap;
        }

        try
        {
            using var inStream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(inStream))
            {
                writer.WriteBytes(bytes);
                await writer.StoreAsync();
                await writer.FlushAsync();
                writer.DetachStream();
            }
            inStream.Seek(0);

            var decoder = await BitmapDecoder.CreateAsync(inStream);
            var softwareBitmap = await decoder.GetSoftwareBitmapAsync(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Premultiplied);

            int width = softwareBitmap.PixelWidth;
            int height = softwareBitmap.PixelHeight;

            int bufferSize = width * height * 4;
            var buffer = new Windows.Storage.Streams.Buffer((uint)bufferSize);
            softwareBitmap.CopyToBuffer(buffer);

            byte[] pixelData = buffer.ToArray();
            ApplyFilterInPlace(pixelData, filter);

            var modifiedBuffer = pixelData.AsBuffer();
            var resultBitmap = new SoftwareBitmap(BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Premultiplied);
            resultBitmap.CopyFromBuffer(modifiedBuffer);

            var source = new SoftwareBitmapSource();
            await source.SetBitmapAsync(resultBitmap);
            return source;
        }
        catch
        {
            // Fallback a imagen sin procesar si la decodificación falla
            var fallback = new BitmapImage();
            using var stream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(stream))
            {
                writer.WriteBytes(bytes);
                await writer.StoreAsync();
                await writer.FlushAsync();
                writer.DetachStream();
            }
            stream.Seek(0);
            await fallback.SetSourceAsync(stream);
            return fallback;
        }
    }

    private static void ApplyFilterInPlace(byte[] bgra, MangaImageFilter filter)
    {
        switch (filter)
        {
            case MangaImageFilter.PureInk:
                ApplyPureInk(bgra);
                break;
            case MangaImageFilter.HighContrast:
                ApplyHighContrast(bgra);
                break;
            case MangaImageFilter.Inverted:
                ApplyInverted(bgra);
                break;
            case MangaImageFilter.WarmPaper:
                ApplyWarmPaper(bgra);
                break;
        }
    }

    private static void ApplyPureInk(byte[] bgra)
    {
        // Precalcular tabla LUT para rendimiento instantáneo
        byte[] lut = new byte[256];
        for (int i = 0; i < 256; i++)
        {
            if (i >= 195) lut[i] = 255; // Fondo blanco puro
            else if (i <= 75) lut[i] = 0; // Tinta negra pura
            else
            {
                // Escalamiento lineal suave en tonos intermedios
                double t = (double)(i - 75) / (195 - 75);
                lut[i] = (byte)Math.Clamp(t * 255.0, 0, 255);
            }
        }

        for (int i = 0; i < bgra.Length; i += 4)
        {
            // bgra: B=0, G=1, R=2, A=3
            int y = (bgra[i + 2] * 77 + bgra[i + 1] * 150 + bgra[i] * 29) >> 8;
            byte v = lut[y];
            bgra[i] = v;
            bgra[i + 1] = v;
            bgra[i + 2] = v;
        }
    }

    private static void ApplyHighContrast(byte[] bgra)
    {
        byte[] lut = new byte[256];
        for (int i = 0; i < 256; i++)
        {
            if (i >= 220) lut[i] = 255;
            else if (i <= 50) lut[i] = 0;
            else
            {
                double t = (double)(i - 50) / (220 - 50);
                lut[i] = (byte)Math.Clamp(t * 255.0, 0, 255);
            }
        }

        for (int i = 0; i < bgra.Length; i += 4)
        {
            bgra[i] = lut[bgra[i]];
            bgra[i + 1] = lut[bgra[i + 1]];
            bgra[i + 2] = lut[bgra[i + 2]];
        }
    }

    private static void ApplyInverted(byte[] bgra)
    {
        for (int i = 0; i < bgra.Length; i += 4)
        {
            bgra[i] = (byte)(255 - bgra[i]);
            bgra[i + 1] = (byte)(255 - bgra[i + 1]);
            bgra[i + 2] = (byte)(255 - bgra[i + 2]);
        }
    }

    private static void ApplyWarmPaper(byte[] bgra)
    {
        for (int i = 0; i < bgra.Length; i += 4)
        {
            int y = (bgra[i + 2] * 77 + bgra[i + 1] * 150 + bgra[i] * 29) >> 8;
            bgra[i] = (byte)Math.Max(0, y - 22);        // Azul atenuado
            bgra[i + 1] = (byte)Math.Clamp(y + 8, 0, 255); // Verde ligeramente cálido
            bgra[i + 2] = (byte)Math.Clamp(y + 24, 0, 255); // Rojo cálido (papel sepia)
        }
    }
}
