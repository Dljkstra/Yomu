using MangaReader.Domain.Common;
using Xunit;

namespace MangaReader.Tests;

public class ImageCropAnalyzerTests
{
    private static byte[] CreateSolidImage(int width, int height, byte r, byte g, byte b)
    {
        var bgra = new byte[width * height * 4];
        for (int i = 0; i < bgra.Length; i += 4)
        {
            bgra[i] = b;
            bgra[i + 1] = g;
            bgra[i + 2] = r;
            bgra[i + 3] = 255;
        }
        return bgra;
    }

    private static void PaintRect(byte[] bgra, int imgWidth, int rx, int ry, int rw, int rh, byte r, byte g, byte b)
    {
        for (int y = ry; y < ry + rh; y++)
        {
            for (int x = rx; x < rx + rw; x++)
            {
                int idx = (y * imgWidth + x) * 4;
                bgra[idx] = b;
                bgra[idx + 1] = g;
                bgra[idx + 2] = r;
                bgra[idx + 3] = 255;
            }
        }
    }

    [Fact]
    public void DetectContentBounds_WhiteMargins_CropsAndPreservesContent()
    {
        int w = 200, h = 300;
        var bgra = CreateSolidImage(w, h, 255, 255, 255);
        // Dibujar viñeta oscura centrada con márgenes de 30px
        PaintRect(bgra, w, 30, 40, 140, 220, 20, 20, 20);

        var rect = ImageCropAnalyzer.DetectContentBounds(bgra, w, h);

        Assert.NotNull(rect);
        Assert.True(rect!.Value.X <= 30 && rect.Value.X >= 20);
        Assert.True(rect.Value.Y <= 40 && rect.Value.Y >= 30);
        Assert.True(rect.Value.Width >= 140 && rect.Value.Width < w);
        Assert.True(rect.Value.Height >= 220 && rect.Value.Height < h);

        var cropped = ImageCropAnalyzer.CropBgra(bgra, w, rect.Value);
        Assert.Equal(rect.Value.Width * rect.Value.Height * 4, cropped.Length);
    }

    [Fact]
    public void DetectContentBounds_BlackMargins_CropsCleanly()
    {
        int w = 200, h = 200;
        var bgra = CreateSolidImage(w, h, 0, 0, 0);
        PaintRect(bgra, w, 25, 25, 150, 150, 200, 200, 200);

        var rect = ImageCropAnalyzer.DetectContentBounds(bgra, w, h);

        Assert.NotNull(rect);
        Assert.True(rect!.Value.Width < w);
        Assert.True(rect.Value.Height < h);
    }

    [Fact]
    public void DetectContentBounds_FullBleedImage_ReturnsNull()
    {
        int w = 120, h = 120;
        var bgra = CreateSolidImage(w, h, 100, 120, 140);

        var rect = ImageCropAnalyzer.DetectContentBounds(bgra, w, h);

        Assert.Null(rect);
    }

    [Fact]
    public void DetectContentBounds_BlankPage_ReturnsNullWithoutCollapsing()
    {
        int w = 120, h = 120;
        var bgra = CreateSolidImage(w, h, 255, 255, 255);

        var rect = ImageCropAnalyzer.DetectContentBounds(bgra, w, h);

        Assert.Null(rect);
    }
}
