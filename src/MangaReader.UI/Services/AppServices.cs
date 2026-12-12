using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using MangaReader.Engines;
using MangaReader.Infrastructure.CoverProviders;
using MangaReader.Infrastructure.Data;
using MangaReader.Infrastructure.Services;
using Microsoft.UI.Xaml;

namespace MangaReader.UI.Services;

public class ThemeService
{
    private readonly ISettingsRepository _settingsRepository;
    private Window? _mainWindow;

    public ThemeService(ISettingsRepository settingsRepository)
    {
        _settingsRepository = settingsRepository;
    }

    public void RegisterWindow(Window window)
    {
        _mainWindow = window;
    }

    public async Task ApplySavedThemeAsync()
    {
        var settings = await _settingsRepository.GetSettingsAsync();
        ApplyTheme(settings.Theme);
    }

    public void ApplyTheme(AppThemeMode theme)
    {
        if (_mainWindow?.Content is FrameworkElement rootElement)
        {
            rootElement.RequestedTheme = theme switch
            {
                AppThemeMode.Light => ElementTheme.Light,
                AppThemeMode.Dark => ElementTheme.Dark,
                _ => ElementTheme.Default
            };
        }
    }
}

public static class AppServices
{
    public static SqliteDatabaseContext DatabaseContext { get; } = new(DataPaths.DatabasePath);
    public static IBookRepository BookRepository { get; } = new SqliteBookRepository(DatabaseContext);
    public static ICategoryRepository CategoryRepository { get; } = new SqliteCategoryRepository(DatabaseContext);
    public static IAnnotationRepository AnnotationRepository { get; } = new SqliteAnnotationRepository(DatabaseContext);
    public static IBookmarkRepository BookmarkRepository { get; } = new SqliteBookmarkRepository(DatabaseContext);
    public static IReadingStatsRepository ReadingStatsRepository { get; } = new SqliteReadingStatsRepository(DatabaseContext);
    public static IPageTextRepository PageTextRepository { get; } = new SqlitePageTextRepository(DatabaseContext);
    public static IPageTextExtractor OcrExtractor { get; } = new WindowsOcrTextExtractor();
    public static PageTextIndexService PageTextIndex { get; } = new(OcrExtractor, PageTextRepository);
    public static ISettingsRepository SettingsRepository { get; } = new SqliteSettingsRepository(DatabaseContext);
    public static IFileDetectionService DetectionService { get; } = new FileDetectionService();
    public static IPdfRendererService PdfRenderer { get; } = new WindowsPdfRendererService();
    public static IPdfToEpubConverter PdfToEpubConverter { get; } = new PdfToEpubConverterService(PdfRenderer, OcrExtractor);
    public static ICoverService CoverService { get; } = new CoverService(customCoversDir: DataPaths.CoversPath, pdfRenderer: PdfRenderer);
    public static IOnlineCoverSearchService OnlineCoverSearch { get; } = new OnlineCoverSearchService(
        new ICoverProvider[]
        {
            new MangaDexCoverProvider(),
            new AniListCoverProvider(),
            new OpenLibraryCoverProvider(),
            new GoogleBooksCoverProvider()
        },
        CoverService, BookRepository);
    public static IFolderScannerService ScannerService { get; } = new FolderScannerService(BookRepository, SettingsRepository, DetectionService, CoverService);
    public static IGoogleDriveService GoogleDrive { get; } = new GoogleDriveService();
    public static LibraryWatcherService WatcherService { get; } = new(SettingsRepository, ScannerService, BookRepository, DetectionService, CoverService);
    public static ThemeService ThemeService { get; } = new(SettingsRepository);
    public static LocalNeuralTtsService NeuralTts { get; } = new();
    public static LocalizationService Loc => LocalizationService.Instance;

    public static IMangaReaderEngine CreateMangaEngine(string? filePath = null)
    {
        if (filePath != null && filePath.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return new PdfMangaReaderEngine();
        }
        return new MangaReaderEngine();
    }

    public static IEpubReaderEngine CreateEpubEngine() => new EpubReaderEngine();
}
