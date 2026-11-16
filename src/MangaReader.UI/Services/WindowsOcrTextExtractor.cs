using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace MangaReader.UI.Services;

/// <summary>
/// Reconocimiento óptico en el dispositivo con Windows.Media.Ocr (no requiere NPU,
/// funciona en cualquier Windows 10/11 con el paquete de idioma instalado). Si no hay
/// motor disponible, <see cref="IsAvailable"/> es false y la funcionalidad se oculta.
/// </summary>
public sealed class WindowsOcrTextExtractor : IPageTextExtractor
{
    private readonly OcrEngine? _engine;

    public WindowsOcrTextExtractor(string? preferredLanguageTag = null)
    {
        _engine = TryCreateEngine(preferredLanguageTag);
        LanguageTag = _engine?.RecognizerLanguage?.LanguageTag ?? string.Empty;
    }

    public bool IsAvailable => _engine is not null;

    public string LanguageTag { get; }

    /// <summary>
    /// Elige motor: idioma preferido → idioma del perfil → cualquier reconocido
    /// instalado. Devuelve null si Windows no tiene ninguno (feature oculta).
    /// </summary>
    private static OcrEngine? TryCreateEngine(string? preferred)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(preferred))
            {
                var lang = new Language(preferred);
                if (OcrEngine.AvailableRecognizerLanguages.Any(l =>
                        string.Equals(l.LanguageTag, preferred, StringComparison.OrdinalIgnoreCase)))
                {
                    return OcrEngine.TryCreateFromLanguage(lang);
                }
            }

            var fromProfile = OcrEngine.TryCreateFromUserProfileLanguages();
            if (fromProfile != null) return fromProfile;

            var first = OcrEngine.AvailableRecognizerLanguages.FirstOrDefault();
            return first != null ? OcrEngine.TryCreateFromLanguage(first) : null;
        }
        catch
        {
            return null;
        }
    }

    public async Task<OcrPageResult?> ExtractAsync(byte[] pageImage, CancellationToken cancellationToken = default)
    {
        if (_engine is null || pageImage.Length == 0) return null;

        try
        {
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(pageImage.AsBuffer());
            stream.Seek(0);

            var decoder = await BitmapDecoder.CreateAsync(stream);

            // Reducimos imágenes muy grandes: el OCR es más rápido y no pierde apenas precisión.
            const uint MaxDim = 1800;
            var transform = new BitmapTransform();
            if (decoder.PixelWidth > MaxDim || decoder.PixelHeight > MaxDim)
            {
                double scale = Math.Min((double)MaxDim / decoder.PixelWidth, (double)MaxDim / decoder.PixelHeight);
                transform.ScaledWidth = (uint)Math.Max(1, (int)(decoder.PixelWidth * scale));
                transform.ScaledHeight = (uint)Math.Max(1, (int)(decoder.PixelHeight * scale));
            }

            using SoftwareBitmap bitmap = await decoder.GetSoftwareBitmapAsync(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Premultiplied,
                transform,
                ExifOrientationMode.RespectExifOrientation,
                ColorManagementMode.ColorManageToSRgb);

            var result = await _engine.RecognizeAsync(bitmap);
            cancellationToken.ThrowIfCancellationRequested();

            int bmpW = Math.Max(1, bitmap.PixelWidth);
            int bmpH = Math.Max(1, bitmap.PixelHeight);

            var words = new List<OcrWordBox>();
            foreach (var line in result.Lines)
            {
                foreach (var w in line.Words)
                {
                    Rect r = w.BoundingRect;
                    words.Add(new OcrWordBox(
                        w.Text,
                        r.X / bmpW, r.Y / bmpH, r.Width / bmpW, r.Height / bmpH));
                }
            }

            string fullText = string.Join(" ",
                result.Lines.Select(l => l.Text).Where(t => !string.IsNullOrWhiteSpace(t)));

            return new OcrPageResult(fullText, words);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // Página ilegible / formato no soportado por el decodificador: sin texto.
            return null;
        }
    }
}
