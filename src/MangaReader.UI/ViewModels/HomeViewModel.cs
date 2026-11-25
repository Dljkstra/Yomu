using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using MangaReader.UI.Services;

namespace MangaReader.UI.ViewModels;

/// <summary>
/// ViewModel del centro de inicio (Home): resume la actividad del lector,
/// expone el carrusel dinámico de destacados, la sección "Continuar leyendo",
/// los añadidos recientes y las métricas globales de la biblioteca.
/// </summary>
public partial class HomeViewModel : ObservableObject
{
    private readonly IBookRepository _bookRepository;
    private readonly ICoverService _coverService;

    // Número máximo de elementos que muestra el carrusel dinámico
    private const int HeroMaxItems = 5;

    public HomeViewModel()
    {
        _bookRepository = AppServices.BookRepository;
        _coverService = AppServices.CoverService;
        AppServices.Loc.LanguageChanged += () =>
        {
            OnPropertyChanged(string.Empty);
            _ = LoadAsync();
        };
    }

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _hasContent;

    [ObservableProperty]
    private bool _isEmpty = true;

    // Índice activo del carrusel (sincroniza slider + miniaturas)
    [ObservableProperty]
    private int _heroSelectedIndex;

    // Métricas de biblioteca
    [ObservableProperty]
    private string _totalTitlesText = "0";

    [ObservableProperty]
    private int _mangaCount;

    [ObservableProperty]
    private int _bookCount;

    [ObservableProperty]
    private int _inProgressCount;

    [ObservableProperty]
    private int _completedCount;

    [ObservableProperty]
    private int _favoritesCount;

    [ObservableProperty]
    private int _addedThisWeekCount;

    [ObservableProperty]
    private string _indexedVolume = "0 MB";

    [ObservableProperty]
    private string _lastSessionText = "Sin lecturas aún";

    [ObservableProperty]
    private string _libraryBreakdown = "mangas · 0 libros";

    [ObservableProperty]
    private string _weeklyReadingTimeText = "0 min";

    [ObservableProperty]
    private string _readingStreakText = "Racha: 0 días";

    public string LngActivitySummary => AppServices.Loc["Home_ActivitySummary"];
    public string LngReadingThisWeek => AppServices.Loc["Home_ReadingThisWeek"];
    public string LngTitlesInLibrary => AppServices.Loc["Home_TitlesInLibrary"];
    public string LngInProgress => AppServices.Loc["Home_InProgress"];
    public string LngInProgressSubtitle => AppServices.Loc["Home_InProgressSubtitle"];
    public string LngCompleted => AppServices.Loc["Home_Completed"];
    public string LngCompletedSubtitle => AppServices.Loc["Home_CompletedSubtitle"];
    public string LngFavorites => AppServices.Loc["Home_Favorites"];
    public string LngFavoritesSubtitle => AppServices.Loc["Home_FavoritesSubtitle"];
    public string LngAddedThisWeek => AppServices.Loc["Home_AddedThisWeek"];
    public string LngContinueReadingHeader => AppServices.Loc["Home_ContinueReadingHeader"];
    public string LngRecentProgressBadge => AppServices.Loc["Home_RecentProgressBadge"];
    public string LngFullHistory => AppServices.Loc["Home_FullHistory"];
    public string LngRecentlyAddedHeader => AppServices.Loc["Home_RecentlyAddedHeader"];
    public string LngEmptyTitle => AppServices.Loc["Home_EmptyTitle"];
    public string LngEmptyDesc => AppServices.Loc["Home_EmptyDesc"];
    public string LngEmptyAddButton => AppServices.Loc["Home_EmptyAddButton"];
    public string LngResumeReading => AppServices.Loc["Home_ResumeReading"];
    public string LngChapters => AppServices.Loc["Home_Chapters"];
    public string LngContinueBadge => AppServices.Loc["Home_ContinueBadge"];
    public string LngResumeButton => AppServices.Loc["Home_ResumeButton"];

    // Colecciones enlazadas a la vista
    public ObservableCollection<Book> HeroItems { get; } = new();
    public ObservableCollection<Book> ContinueReadingBooks { get; } = new();
    public ObservableCollection<Book> RecentlyAddedBooks { get; } = new();

    /// <summary>Se solicita abrir un libro en su lector correspondiente.</summary>
    public event Action<Book>? OnOpenBookRequested;

    /// <summary>Se solicita navegar a una biblioteca completa (Manga o EPUB).</summary>
    public event Action<ContentType>? OnNavigateToLibraryRequested;

    /// <summary>Se solicita abrir la sección de Carpetas y Escáner (estado vacío).</summary>
    public event Action? OnNavigateToScannerRequested;

    /// <summary>Clic en una tarjeta: abre la ficha de detalle del título.</summary>
    public event Action<Book>? OnShowDetailRequested;

    public void ShowDetail(Book book) => OnShowDetailRequested?.Invoke(book);

    /// <summary>Copia visible de la biblioteca para el estante conmutador de la ficha.</summary>
    public IReadOnlyList<Book> VisibleSnapshot { get; private set; } = Array.Empty<Book>();

    public Book? HeroSelectedItem =>
        HeroItems.Count > 0 && HeroSelectedIndex >= 0 && HeroSelectedIndex < HeroItems.Count
            ? HeroItems[HeroSelectedIndex]
            : null;

    public async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            var all = await _bookRepository.GetAllAsync();
            var visible = all.Where(b => !b.IsHidden && !b.IsMissing).ToList();
            VisibleSnapshot = visible;

            HasContent = visible.Count > 0;
            IsEmpty = visible.Count == 0;

            MangaCount = visible.Count(b => b.ContentType == ContentType.Manga);
            BookCount = visible.Count(b => b.ContentType == ContentType.Book);
            LibraryBreakdown = AppServices.Loc.Get("Home_MangaAndBooksCount", MangaCount, BookCount);
            InProgressCount = visible.Count(b => b.ReadingPosition > 0 && !b.IsCompleted);
            CompletedCount = visible.Count(b => b.IsCompleted);
            FavoritesCount = visible.Count(b => b.IsFavorite);
            AddedThisWeekCount = visible.Count(b => b.DateAdded >= DateTime.UtcNow.AddDays(-7));
            TotalTitlesText = visible.Count.ToString();
            UpdateIndexedVolume(visible);
            UpdateLastSession(visible);

            var stats = await AppServices.ReadingStatsRepository.GetSummaryAsync();
            int mins = stats.TotalMinutesThisWeek;
            WeeklyReadingTimeText = mins >= 60 ? $"{mins / 60} h {mins % 60} min" : $"{mins} min";
            ReadingStreakText = AppServices.Loc.Get("Home_StreakDays", stats.CurrentStreakDays);

            // El orden de prioridad del carrusel: en progreso reciente -> favoritos -> añadidos recientes
            var heroSource = visible
                .Where(b => b.ReadingPosition > 0 && !b.IsCompleted)
                .OrderByDescending(b => b.LastRead ?? DateTime.MinValue)
                .Concat(visible.Where(b => b.IsFavorite).OrderByDescending(b => b.LastRead ?? DateTime.MinValue))
                .Concat(visible.OrderByDescending(b => b.DateAdded))
                .GroupBy(b => b.Id)
                .Select(g => g.First())
                .Take(HeroMaxItems)
                .ToList();

            var continueSource = visible
                .Where(b => b.ReadingPosition > 0 && !b.IsCompleted)
                .OrderByDescending(b => b.LastRead ?? DateTime.MinValue)
                .Take(8)
                .ToList();

            var recentSource = visible
                .OrderByDescending(b => b.DateAdded)
                .Take(12)
                .ToList();

            // Asegurar portada disponible para los elementos que se muestran (no crítico)
            foreach (var b in heroSource.Concat(continueSource).Concat(recentSource)
                         .GroupBy(b => b.Id).Select(g => g.First()))
            {
                if (string.IsNullOrEmpty(b.CoverPath) || !File.Exists(b.CoverPath)
                    || b.CoverPath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
                {
                    try { b.CoverPath = await _coverService.GetOrCreateCoverAsync(b); }
                    catch { /* la portada es opcional */ }
                }
            }

            // Y en segundo plano, buscar en línea las que sigan vacías (si hay internet)
            var displayed = heroSource.Concat(continueSource).Concat(recentSource)
                                      .GroupBy(b => b.Id).Select(g => g.First()).ToList();
            _ = Task.Run(() => AppServices.OnlineCoverSearch.EnqueueMissingCoversAsync(displayed));

            Replace(HeroItems, heroSource);
            Replace(ContinueReadingBooks, continueSource);
            Replace(RecentlyAddedBooks, recentSource);

            HeroSelectedIndex = 0;
            OnPropertyChanged(nameof(HeroSelectedItem));
        }
        finally
        {
            IsLoading = false;
        }
    }

    private static void Replace(ObservableCollection<Book> target, IEnumerable<Book> source)
    {
        var list = source.ToList();
        if (target.Count == list.Count && target.Select(b => b.Id).SequenceEqual(list.Select(b => b.Id)))
            return;

        target.Clear();
        foreach (var item in list)
        {
            target.Add(item);
        }
    }

    private void UpdateIndexedVolume(List<Book> books)
    {
        long totalBytes = books.Sum(b => b.FileSize);
        if (totalBytes >= 1024L * 1024L * 1024L)
        {
            IndexedVolume = $"{totalBytes / (1024.0 * 1024.0 * 1024.0):F1} GB";
        }
        else if (totalBytes >= 1024L * 1024L)
        {
            IndexedVolume = $"{totalBytes / (1024.0 * 1024.0):F1} MB";
        }
        else
        {
            IndexedVolume = $"{Math.Max(0, totalBytes / 1024.0):F0} KB";
        }
    }

    private void UpdateLastSession(List<Book> books)
    {
        var last = books.Where(b => b.LastRead.HasValue)
                        .OrderByDescending(b => b.LastRead)
                        .FirstOrDefault();
        LastSessionText = last == null
            ? (AppServices.Loc.IsSpanish ? "Sin lecturas aún" : "No readings yet")
            : AppServices.Loc.Get("Home_FollowUp", last.Title);
    }

    partial void OnHeroSelectedIndexChanged(int value)
    {
        OnPropertyChanged(nameof(HeroSelectedItem));
    }

    [RelayCommand]
    public void OpenBook(Book? book)
    {
        if (book != null)
        {
            OnOpenBookRequested?.Invoke(book);
        }
    }

    [RelayCommand]
    public void AdvanceHero()
    {
        if (HeroItems.Count == 0) return;
        HeroSelectedIndex = (HeroSelectedIndex + 1) % HeroItems.Count;
    }

    [RelayCommand]
    public void GoToLibrary(ContentType contentType)
    {
        OnNavigateToLibraryRequested?.Invoke(contentType);
    }

    [RelayCommand]
    public async Task ToggleFavoriteAsync(Book? book)
    {
        if (book == null) return;
        book.IsFavorite = !book.IsFavorite;
        await _bookRepository.UpdateAsync(book);
    }

    public void RequestOpenScanner() => OnNavigateToScannerRequested?.Invoke();
}
