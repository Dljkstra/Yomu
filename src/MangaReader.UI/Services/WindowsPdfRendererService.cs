using System.IO;
using MangaReader.Domain.Interfaces;
using Windows.Data.Pdf;
using Windows.Storage.Streams;

namespace MangaReader.UI.Services;

public class WindowsPdfRendererService : IPdfRendererService
{
    public async Task<int> GetPageCountAsync(string filePath, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(filePath)) return 0;
        try
        {
            using var fileStream = File.OpenRead(filePath);
            using var randomAccessStream = fileStream.AsRandomAccessStream();
            var doc = await PdfDocument.LoadFromStreamAsync(randomAccessStream);
            return (int)doc.PageCount;
        }
        catch
        {
            return 0;
        }
    }

    public async Task<byte[]?> RenderPageBytesAsync(string filePath, int pageIndex, int? targetWidth = null, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(filePath)) return null;
        try
        {
            using var fileStream = File.OpenRead(filePath);
            using var randomAccessStream = fileStream.AsRandomAccessStream();
            var doc = await PdfDocument.LoadFromStreamAsync(randomAccessStream);
            if (pageIndex < 0 || pageIndex >= doc.PageCount) return null;

            using var page = doc.GetPage((uint)pageIndex);
            using var memStream = new InMemoryRandomAccessStream();
            var options = new PdfPageRenderOptions();
            if (targetWidth.HasValue && targetWidth.Value > 0)
            {
                options.DestinationWidth = (uint)targetWidth.Value;
            }

            await page.RenderToStreamAsync(memStream, options);

            using var reader = new DataReader(memStream.GetInputStreamAt(0));
            await reader.LoadAsync((uint)memStream.Size);
            byte[] bytes = new byte[memStream.Size];
            reader.ReadBytes(bytes);
            return bytes;
        }
        catch
        {
            return null;
        }
    }
}
