namespace MangaReader.Domain.Common;

public readonly record struct CropRect(int X, int Y, int Width, int Height);

/// <summary>
/// Analiza buffers de píxeles BGRA8 para detectar márgenes uniformes (blancos o negros)
/// en páginas de manga/cómic escaneadas sin recortar viñetas ni páginas minimalistas.
/// </summary>
public static class ImageCropAnalyzer
{
    private const byte WhiteThreshold = 236;
    private const byte BlackThreshold = 20;
    private const int PaddingPixels = 6;

    /// <summary>
    /// Calcula el rectángulo de contenido útil. Devuelve null si no hay bordes significativos
    /// que recortar o si la página es mayormente uniforme (ej. página de título o en blanco).
    /// </summary>
    public static CropRect? DetectContentBounds(byte[] bgra, int width, int height)
    {
        if (bgra == null || width < 32 || height < 32 || bgra.Length < width * height * 4)
            return null;

        int stride = width * 4;
        int stepX = width > 800 ? 2 : 1;
        int stepY = height > 800 ? 2 : 1;

        // Determinar el color predominante de las esquinas para decidir si el borde es blanco o negro
        bool borderIsWhite = IsCornerWhite(bgra, width, height, stride);

        int top = 0;
        while (top < height - 1 && IsUniformRow(bgra, top, width, stride, stepX, borderIsWhite))
            top += stepY;

        int bottom = height - 1;
        while (bottom > top && IsUniformRow(bgra, bottom, width, stride, stepX, borderIsWhite))
            bottom -= stepY;

        int left = 0;
        while (left < width - 1 && IsUniformCol(bgra, left, top, bottom, stride, stepY, borderIsWhite))
            left += stepX;

        int right = width - 1;
        while (right > left && IsUniformCol(bgra, right, top, bottom, stride, stepY, borderIsWhite))
            right -= stepX;

        // Aplicar margen de seguridad para no pegar la tinta al borde
        left = Math.Max(0, left - PaddingPixels);
        top = Math.Max(0, top - PaddingPixels);
        right = Math.Min(width - 1, right + PaddingPixels);
        bottom = Math.Min(height - 1, bottom + PaddingPixels);

        int cropW = right - left + 1;
        int cropH = bottom - top + 1;

        // Guardia: no colapsar páginas minimalistas o casi vacías
        if (cropW < width * 0.40 || cropH < height * 0.40)
            return null;

        // Solo recortar si se ahorra al menos un 2% en alguna dimensión
        bool significant = cropW < width * 0.98 || cropH < height * 0.98;
        return significant ? new CropRect(left, top, cropW, cropH) : null;
    }

    private static bool IsCornerWhite(byte[] bgra, int width, int height, int stride)
    {
        int whiteCount = 0;
        Span<(int x, int y)> corners = stackalloc (int, int)[]
        {
            (2, 2), (width - 3, 2), (2, height - 3), (width - 3, height - 3)
        };
        foreach (var (x, y) in corners)
        {
            int idx = y * stride + x * 4;
            if (bgra[idx] >= WhiteThreshold && bgra[idx + 1] >= WhiteThreshold && bgra[idx + 2] >= WhiteThreshold)
                whiteCount++;
        }
        return whiteCount >= 2;
    }

    private static bool IsUniformRow(byte[] bgra, int y, int width, int stride, int stepX, bool white)
    {
        int rowOffset = y * stride;
        int samples = 0;
        int inkSamples = 0;
        for (int x = 0; x < width; x += stepX)
        {
            int idx = rowOffset + x * 4;
            samples++;
            if (!IsBorderPixel(bgra[idx], bgra[idx + 1], bgra[idx + 2], bgra[idx + 3], white))
            {
                inkSamples++;
                if (inkSamples * 100 > samples * 2 && inkSamples > 3)
                    return false;
            }
        }
        return true;
    }

    private static bool IsUniformCol(byte[] bgra, int x, int top, int bottom, int stride, int stepY, bool white)
    {
        int colByte = x * 4;
        int samples = 0;
        int inkSamples = 0;
        for (int y = top; y <= bottom; y += stepY)
        {
            int idx = y * stride + colByte;
            samples++;
            if (!IsBorderPixel(bgra[idx], bgra[idx + 1], bgra[idx + 2], bgra[idx + 3], white))
            {
                inkSamples++;
                if (inkSamples * 100 > samples * 2 && inkSamples > 3)
                    return false;
            }
        }
        return true;
    }

    private static bool IsBorderPixel(byte b, byte g, byte r, byte a, bool white)
    {
        if (a < 16) return true;
        if (white)
            return r >= WhiteThreshold && g >= WhiteThreshold && b >= WhiteThreshold;
        return r <= BlackThreshold && g <= BlackThreshold && b <= BlackThreshold;
    }

    /// <summary>
    /// Extrae un sub-buffer BGRA8 recortado al rectángulo especificado.
    /// </summary>
    public static byte[] CropBgra(byte[] bgra, int srcWidth, CropRect rect)
    {
        int srcStride = srcWidth * 4;
        int dstStride = rect.Width * 4;
        var dst = new byte[dstStride * rect.Height];
        for (int row = 0; row < rect.Height; row++)
        {
            Buffer.BlockCopy(bgra, (rect.Y + row) * srcStride + rect.X * 4, dst, row * dstStride, dstStride);
        }
        return dst;
    }
}
