namespace MangaReader.Domain.Interfaces;

public interface IPdfRendererService
{
    Task<int> GetPageCountAsync(string filePath, CancellationToken cancellationToken = default);
    Task<byte[]?> RenderPageBytesAsync(string filePath, int pageIndex, int? targetWidth = null, CancellationToken cancellationToken = default);
}
