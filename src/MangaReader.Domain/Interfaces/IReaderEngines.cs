using MangaReader.Domain.Models;

namespace MangaReader.Domain.Interfaces;

public class MangaPageInfo
{
    public int Index { get; set; }
    public string EntryName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public long Size { get; set; }
}

public interface IMangaReaderEngine : IDisposable
{
    Task<bool> LoadAsync(string filePath, CancellationToken cancellationToken = default);
    IReadOnlyList<MangaPageInfo> Pages { get; }
    int TotalPages { get; }
    ComicInfo? ComicInfo { get; }
    Task<Stream?> GetPageStreamAsync(int pageIndex, CancellationToken cancellationToken = default);
    Task<byte[]?> GetPageBytesAsync(int pageIndex, CancellationToken cancellationToken = default);

    /// <summary>
    /// Precarga una página en el caché del motor sin renderizarla.
    /// Implementación por defecto: no-op para motores sin caché de precarga.
    /// </summary>
    Task PreloadAsync(int pageIndex, CancellationToken cancellationToken = default) => Task.CompletedTask;

    void Close();
}

public class EpubTocItem
{
    public string Title { get; set; } = string.Empty;
    public string ContentFileName { get; set; } = string.Empty;
    public string? Anchor { get; set; }
    public List<EpubTocItem> Children { get; set; } = new();
}

public class EpubSpineItem
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
}

public interface IEpubReaderEngine : IDisposable
{
    Task<bool> LoadAsync(string filePath, CancellationToken cancellationToken = default);
    string Title { get; }
    string Author { get; }
    string? Description { get; }
    IReadOnlyList<EpubTocItem> TableOfContents { get; }
    IReadOnlyList<EpubSpineItem> Spine { get; }
    Task<string> RenderChapterHtmlAsync(
        string spineItemIdOrHref,
        EpubTheme theme,
        double fontSize,
        string fontFamily,
        double lineHeight,
        double marginWidth,
        CancellationToken cancellationToken = default);
    Task<byte[]?> GetResourceBytesAsync(string resourcePath);
    void Close();
}
