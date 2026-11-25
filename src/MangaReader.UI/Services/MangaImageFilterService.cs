using System.Runtime.InteropServices.WindowsRuntime;
using MangaReader.Domain.Models;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace MangaReader.UI.Services;

public static class MangaImageFilterService
{
    private static readonly byte[] PureInkLut = BuildLut(75, 195);
    private static readonly byte[] HighContrastLut = BuildLut(50, 220);

    private static byte[] BuildLut(int blackPoint, int whitePoint)
    {
        var lut = new byte[256];
        double span = whitePoint - blackPoint;
        for (int i = 0; i < 256; i++)
        {
            if (i >= whitePoint) lut[i] = 255;
            else if (i <= blackPoint) lut[i] = 0;
            else lut[i] = (byte)Math.Clamp(((i - blackPoint) / span) * 255.0, 0, 255);
        }
        return lut;
    }

    public static async Task<ImageSource?> ProcessImageAsync(byte[] bytes, MangaImageFilter filter, CancellationToken token = default)
        => await ProcessImageAsync(bytes, filter, autoCrop: false, token);

    public static async Task<ImageSource?> ProcessImageAsync(byte[] bytes, MangaImageFilter filter, bool autoCrop, CancellationToken token = default)
    {
        if (bytes == null || bytes.Length == 0) return null;
        token.ThrowIfCancellationRequested();

        if (filter == MangaImageFilter.None && !autoCrop)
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
            token.ThrowIfCancellationRequested();
            stream.Seek(0);
            await bitmap.SetSourceAsync(stream);
            return bitmap;
        }

        try
        {
            using SoftwareBitmap? resultBitmap = await Task.Run(async () =>
            {
                token.ThrowIfCancellationRequested();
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
                using var softwareBitmap = await decoder.GetSoftwareBitmapAsync(
                    BitmapPixelFormat.Bgra8,
                    BitmapAlphaMode.Premultiplied);

                token.ThrowIfCancellationRequested();

                int width = softwareBitmap.PixelWidth;
                int height = softwareBitmap.PixelHeight;
                int bufferSize = width * height * 4;
                var buffer = new Windows.Storage.Streams.Buffer((uint)bufferSize);
                softwareBitmap.CopyToBuffer(buffer);

                byte[] pixelData = buffer.ToArray();

                if (autoCrop)
                {
                    var crop = Domain.Common.ImageCropAnalyzer.DetectContentBounds(pixelData, width, height);
                    if (crop.HasValue)
                    {
                        pixelData = Domain.Common.ImageCropAnalyzer.CropBgra(pixelData, width, crop.Value);
                        width = crop.Value.Width;
                        height = crop.Value.Height;
                    }
                }

                if (filter != MangaImageFilter.None)
                {
                    ApplyFilterInPlace(pixelData, filter);
                }

                token.ThrowIfCancellationRequested();

                var processed = new SoftwareBitmap(BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Premultiplied);
                processed.CopyFromBuffer(pixelData.AsBuffer());
                return processed;
            }, token);

            if (resultBitmap == null || token.IsCancellationRequested) return null;

            var source = new SoftwareBitmapSource();
            await source.SetBitmapAsync(resultBitmap);
            return source;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            if (token.IsCancellationRequested) return null;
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
        var lut = PureInkLut;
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
        var lut = HighContrastLut;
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
