using MangaReader.Domain.Models;

namespace MangaReader.Domain.Interfaces;

public interface IBookRepository
{
    Task<Book?> GetByIdAsync(string id);
    Task<Book?> GetByPathAsync(string filePath);
    Task<Book?> GetByQuickHashAsync(string quickHash);
    Task<List<Book>> GetAllAsync(ContentType? contentType = null, bool includeHidden = false);
    Task<List<Book>> GetRecentAsync(ContentType? contentType = null, int limit = 20);
    Task<List<Book>> SearchAsync(string query, ContentType? contentType = null, string? categoryId = null);
    Task AddAsync(Book book);
    Task UpdateAsync(Book book);
    Task UpdateProgressAsync(string bookId, int currentPage, int totalPages, double readingPosition, string? chapterId = null, double scrollOffset = 0.0);
    Task SetHiddenAsync(string bookId, bool isHidden);
    Task DeleteAsync(string bookId);
    Task<bool> ExistsByPathAsync(string filePath);
    Task<HashSet<string>> GetAllFilePathsAsync();
    Task MarkMissingAsync(string bookId, bool isMissing);
    Task ExportLibraryBackupAsync(string destinationFilePath);
    Task ImportLibraryBackupAsync(string sourceFilePath);
    Task<int> OptimizeLibraryAsync(string? coversDirectory = null);
}

public interface IAnnotationRepository
{
    Task AddAsync(Annotation annotation);
    Task UpdateAsync(Annotation annotation);
    Task DeleteAsync(string id);
    Task<Annotation?> GetByIdAsync(string id);
    Task<List<Annotation>> GetForBookAsync(string bookId);
    Task<List<Annotation>> GetForChapterAsync(string bookId, string chapterId);
}

public interface IBookmarkRepository
{
    Task AddAsync(Bookmark bookmark);
    Task DeleteAsync(string id);
    Task<List<Bookmark>> GetForBookAsync(string bookId);
    Task<bool> IsBookmarkedAsync(string bookId, int pageNumber);
    Task<bool> ToggleBookmarkAsync(string bookId, int pageNumber, string? note = null);
    Task AddOrUpdateAsync(string bookId, int pageNumber, string? note = null);
}

public interface ICategoryRepository
{
    Task<List<Category>> GetAllAsync(ContentType? targetType = null);
    Task<Category?> GetByIdAsync(string id);
    Task AddAsync(Category category);
    Task UpdateAsync(Category category);
    Task DeleteAsync(string id);
}

public interface ISettingsRepository
{
    Task<AppSettings> GetSettingsAsync();
    Task SaveSettingsAsync(AppSettings settings);
    Task<List<WatchedFolder>> GetWatchedFoldersAsync();
    Task AddWatchedFolderAsync(WatchedFolder folder);
    Task UpdateWatchedFolderAsync(WatchedFolder folder);
    Task DeleteWatchedFolderAsync(string id);
    Task<List<ExcludedPattern>> GetExcludedPatternsAsync();
    Task AddExcludedPatternAsync(ExcludedPattern pattern);
    Task DeleteExcludedPatternAsync(string id);
}

public class DetectionResult
{
    public FormatType Format { get; set; } = FormatType.Unknown;
    public ContentType SuggestedContentType { get; set; } = ContentType.Manga;
    public string RealMimeType { get; set; } = "application/octet-stream";
    public bool IsValidArchive { get; set; }
    public bool HasImages { get; set; }
    public bool HasEpubStructure { get; set; }
    public string? ErrorMessage { get; set; }
}

public interface IFileDetectionService
{
    Task<DetectionResult> DetectFileAsync(string filePath);
    Task<bool> IsExcludedAsync(string path);
    string ComputeQuickHash(string filePath);
}

public interface ICoverService
{
    Task<string?> GetOrCreateCoverAsync(Book book, CancellationToken cancellationToken = default);
    Task<string> SetCustomCoverAsync(string bookId, string sourceImagePath);
    Task<string?> SaveCoverBytesAsync(Book book, byte[] imageBytes, CancellationToken cancellationToken = default);
    Task ClearCoverCacheAsync();
}

/// <summary>
/// Resultado de una búsqueda en una fuente externa: portada y, si la fuente lo
/// expone, metadatos complementarios (sinopsis, autor, género) para enriquecer la ficha.
/// </summary>
public sealed record CoverCandidate(
    string ImageUrl,
    string Source,
    double Score,
    string? Description = null,
    string? Author = null,
    string? Genre = null);

/// <summary>
/// Fuente en línea de portadas (MangaDex, AniList, Google Books, Open Library...).
/// Cada implementación encapsula su propio protocolo y límites de uso.
/// </summary>
public interface ICoverProvider
{
    string Name { get; }
    bool Supports(ContentType contentType);

    /// <summary>Busca la mejor portada para un título. Devuelve null si no hay coincidencia fiable.</summary>
    Task<CoverCandidate?> FindBestCoverAsync(string title, string? author, ContentType contentType, CancellationToken cancellationToken = default);
}

/// <summary>
/// Orquestador de búsqueda de portadas en línea: conectividad, antirrefresco,
/// orden de proveedores, validación y persistencia a través de ICoverService.
/// </summary>
public interface IOnlineCoverSearchService
{
    /// <summary>Busca portada para un libro concreto (disparador manual; force ignora el enfriamiento de 24 h).</summary>
    Task<bool> SearchCoverAsync(Book book, bool force = false, CancellationToken cancellationToken = default);

    /// <summary>Encola en segundo plano la búsqueda para todos los libros sin portada (disparador automático).</summary>
    Task EnqueueMissingCoversAsync(IEnumerable<Book> books, CancellationToken cancellationToken = default);
}

public class ScanProgressReport
{
    public int FilesDiscovered { get; set; }
    public int FilesProcessed { get; set; }
    public int FilesAdded { get; set; }
    public int FilesSkipped { get; set; }
    public string CurrentFilePath { get; set; } = string.Empty;
    public bool IsCompleted { get; set; }
}

public interface IFolderScannerService
{
    Task ScanFolderAsync(
        string folderPath,
        bool recursive,
        IProgress<ScanProgressReport>? progress = null,
        CancellationToken cancellationToken = default,
        ContentType? targetContentType = null);

    Task ScanAllWatchedFoldersAsync(
        IProgress<ScanProgressReport>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Extrae metadatos del archivo (título, autor, descripción, portada, páginas...)
    /// y los asigna al libro. Reutilizable por el escáner y la apertura manual.
    /// </summary>
    Task PopulateMetadataAsync(Book book, CancellationToken cancellationToken = default);
}

public interface IReadingStatsRepository
{
    Task RecordSessionAsync(string bookId, int durationSeconds, int pagesRead, DateTime? sessionDateLocal = null);
    Task<ReadingStatsSummary> GetSummaryAsync(DateTime? todayLocal = null);
}
