using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using MangaReader.UI.Services;

namespace MangaReader.UI.ViewModels;

public partial class MangaLibraryViewModel : ObservableObject
{
    private readonly IBookRepository _bookRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly IFileDetectionService _detectionService;
    private readonly ICoverService _coverService;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private Category? _selectedCategory;

    [ObservableProperty]
    private string _selectedFilter = "Todos";

    [ObservableProperty]
    private bool _isLoading = false;

    [ObservableProperty]
    private bool _hasBooks = false;

    [ObservableProperty]
    private bool _hasNoBooks = false;

    [ObservableProperty]
    private bool _isEmptyLibrary = false;

    [ObservableProperty]
    private bool _isEmptySearch = false;

    [ObservableProperty]
    private bool _isSearching = false;

    [ObservableProperty]
    private string _emptySearchMessage = string.Empty;

    [ObservableProperty]
    private bool _showFeaturedBanner = false;

    [ObservableProperty]
    private bool _showContinueReading = false;

    // Métricas del Dashboard de inicio
    [ObservableProperty]
    private Book? _featuredBook;

    [ObservableProperty]
    private string _totalTitlesText = "0 Títulos";

    [ObservableProperty]
    private string _readingPace = "0 págs.";

    [ObservableProperty]
    private string _readingTimeTotal = "Sin lecturas aún";

    [ObservableProperty]
    private string _indexedVolume = "0 MB";

    [ObservableProperty]
    private string _quickScanStatus = "Biblioteca local lista";

    public ObservableCollection<Book> Books { get; } = new();
    public ObservableCollection<Book> HeroItems { get; } = new();
    public ObservableCollection<Book> ContinueReadingBooks { get; } = new();
    public ObservableCollection<Category> Categories { get; } = new();

    [ObservableProperty]
    private int _heroSelectedIndex;

    /// <summary>Coincidencias de texto OCR (búsqueda "En el contenido") para la consulta activa.</summary>
    public ObservableCollection<PageTextHit> ContentHits { get; } = new();

    [ObservableProperty]
    private bool _hasContentHits = false;

    [ObservableProperty]
    private bool _showContentSection = false;

    /// <summary>OCR disponible: si es false, la sección "En el contenido" no se muestra.</summary>
    public bool OcrAvailable => AppServices.PageTextIndex.IsAvailable;

    public event Action<Book>? OnOpenBookRequested;

    /// <summary>Abre un manga saltando a una página concreta (desde un resultado de contenido).</summary>
    public event Action<Book, int>? OnOpenBookAtPageRequested;

    /// <summary>Clic sobre el manga: abre su ficha de detalle en lugar del lector.</summary>
    public event Action<Book>? OnShowDetailRequested;

    public void ShowDetail(Book book) => OnShowDetailRequested?.Invoke(book);

    public MangaLibraryViewModel()
    {
        _bookRepository = AppServices.BookRepository;
        _categoryRepository = AppServices.CategoryRepository;
        _detectionService = AppServices.DetectionService;
        _coverService = AppServices.CoverService;
        AppServices.Loc.LanguageChanged += () =>
        {
            UpdateDynamicMetrics();
            _ = LoadBooksAsync();
        };
    }

    [RelayCommand]
    public async Task InitializeAsync()
    {
        await CleanMockDataAsync();
        await LoadCategoriesAsync();
        await LoadBooksAsync();
    }

    private async Task CleanMockDataAsync()
    {
        try
        {
            var existing = await _bookRepository.GetAllAsync(includeHidden: true);
            foreach (var b in existing)
            {
                // Limpiar datos de prueba si tienen ruta vacía o archivo inexistente con tamaño 0
                if (string.IsNullOrWhiteSpace(b.FilePath) || (!File.Exists(b.FilePath) && b.FileSize == 0))
                {
                    await _bookRepository.DeleteAsync(b.Id);
                }
            }

            var cats = await _categoryRepository.GetAllAsync();
            foreach (var c in cats)
            {
                if (c.Name.Contains("(112)") || c.Name.Contains("(88)") || c.Name.Contains("(64)") ||
                    c.Name.Contains("(95)") || c.Name.Contains("(42)") || c.Name.Contains("(120)") ||
                    c.Name.Contains("(37)"))
                {
                    await _categoryRepository.DeleteAsync(c.Id);
                }
            }
        }
        catch { }
    }

    public async Task LoadCategoriesAsync()
    {
        var cats = await _categoryRepository.GetAllAsync(ContentType.Manga);
        Categories.Clear();
        foreach (var cat in cats)
        {
            Categories.Add(cat);
        }
    }

    [RelayCommand]
    public async Task ClearSearchAndFilterAsync()
    {
        SearchText = string.Empty;
        SelectedFilter = "Todos";
        SelectedCategory = null;
        await LoadBooksAsync();
    }

    [RelayCommand]
    public async Task LoadBooksAsync()
    {
        IsLoading = true;
        try
        {
            List<Book> list;
            bool showHidden = SelectedFilter == "Ocultos";

            if (!string.IsNullOrWhiteSpace(SearchText) || SelectedCategory != null)
            {
                list = await _bookRepository.SearchAsync(SearchText, ContentType.Manga, SelectedCategory?.Id);
            }
            else
            {
                list = await _bookRepository.GetAllAsync(ContentType.Manga, includeHidden: showHidden);
            }

            if (SelectedFilter == "En curso")
            {
                list = list.Where(b => b.ReadingPosition > 0 && !b.IsCompleted).ToList();
            }
            else if (SelectedFilter == "Favoritos")
            {
                list = list.Where(b => b.IsFavorite).ToList();
            }
            else if (SelectedFilter == "Terminados")
            {
                list = list.Where(b => b.IsCompleted).ToList();
            }
            else if (SelectedFilter == "Ocultos")
            {
                list = list.Where(b => b.IsHidden).ToList();
            }
            else if (SelectedFilter == "Sin empezar")
            {
                list = list.Where(b => b.ReadingPosition <= 0 && !b.IsCompleted && b.CurrentPage <= 1).ToList();
            }
            else if (SelectedFilter == "Casi terminados")
            {
                list = list.Where(b => b.ReadingPosition >= 50.0 && !b.IsCompleted).ToList();
            }

            Books.Clear();
            ContinueReadingBooks.Clear();

            foreach (var book in list)
            {
                if (string.IsNullOrEmpty(book.CoverPath) || !File.Exists(book.CoverPath)
                    || book.CoverPath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
                {
                    book.CoverPath = await _coverService.GetOrCreateCoverAsync(book);
                }
                Books.Add(book);
            }

            // Relleno automático: los que siguen sin portada se buscan en línea
            // en segundo plano (MangaDex/AniList), si hay internet y sin saturar la red
            var snapshot = list.ToList();
            _ = Task.Run(() => AppServices.OnlineCoverSearch.EnqueueMissingCoversAsync(snapshot));

            // Poblar carrusel Hero (hasta 5 mangas: en curso -> favoritos -> añadidos recientes)
            var heroSource = Books
                .Where(b => b.ReadingPosition > 0 && !b.IsCompleted)
                .OrderByDescending(b => b.LastRead ?? DateTime.MinValue)
                .Concat(Books.Where(b => b.IsFavorite).OrderByDescending(b => b.LastRead ?? DateTime.MinValue))
                .Concat(Books.OrderByDescending(b => b.DateAdded))
                .GroupBy(b => b.Id)
                .Select(g => g.First())
                .Take(5)
                .ToList();

            HeroItems.Clear();
            foreach (var h in heroSource) HeroItems.Add(h);
            HeroSelectedIndex = 0;

            FeaturedBook = HeroItems.FirstOrDefault();

            // Continuar leyendo (títulos con progreso reciente)
            var activeReading = Books.Where(b => b.ReadingPosition > 0 && !b.IsCompleted)
                                     .OrderByDescending(b => b.LastRead)
                                     .Take(3)
                                     .ToList();
            foreach (var b in activeReading)
            {
                ContinueReadingBooks.Add(b);
            }

            IsSearching = !string.IsNullOrWhiteSpace(SearchText);
            bool hasFilter = IsSearching || SelectedCategory != null || (SelectedFilter != "Todos" && !string.IsNullOrEmpty(SelectedFilter));

            // Búsqueda "En el contenido": solo con consulta activa y OCR disponible.
            ContentHits.Clear();
            if (IsSearching && AppServices.PageTextIndex.IsAvailable)
            {
                try
                {
                    var hits = await AppServices.PageTextRepository.SearchAsync(SearchText, ContentType.Manga, limit: 30);
                    foreach (var h in hits) ContentHits.Add(h);
                }
                catch { /* la búsqueda por título sigue funcionando aunque el contenido falle */ }
            }
            HasContentHits = ContentHits.Count > 0;
            ShowContentSection = IsSearching && HasContentHits;

            HasBooks = Books.Count > 0;
            HasNoBooks = Books.Count == 0;
            IsEmptyLibrary = Books.Count == 0 && !hasFilter;
            IsEmptySearch = Books.Count == 0 && hasFilter && !HasContentHits;

            ShowFeaturedBanner = FeaturedBook != null && !IsSearching;
            ShowContinueReading = ContinueReadingBooks.Count > 0 && !IsSearching;

            bool isEs = AppServices.Loc.IsSpanish;
            if (IsSearching)
            {
                EmptySearchMessage = isEs 
                    ? $"No se encontraron mangas que coincidan con \"{SearchText}\"." 
                    : $"No manga found matching \"{SearchText}\".";
            }
            else if (SelectedCategory != null)
            {
                EmptySearchMessage = isEs 
                    ? $"No se encontraron mangas en la categoría \"{SelectedCategory.Name}\"." 
                    : $"No manga found in category \"{SelectedCategory.Name}\".";
            }
            else if (SelectedFilter != "Todos")
            {
                EmptySearchMessage = isEs 
                    ? $"No se encontraron mangas con el filtro \"{SelectedFilter}\"." 
                    : $"No manga found with filter \"{SelectedFilter}\".";
            }
            else
            {
                EmptySearchMessage = isEs 
                    ? "No hay mangas disponibles en este momento." 
                    : "No manga available at this moment.";
            }

            UpdateDynamicMetrics();
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void UpdateDynamicMetrics()
    {
        TotalTitlesText = $"{Books.Count} Título{(Books.Count == 1 ? "" : "s")}";

        long totalBytes = Books.Sum(b => b.FileSize);
        if (totalBytes > 1024L * 1024L * 1024L)
        {
            IndexedVolume = $"{totalBytes / (1024.0 * 1024.0 * 1024.0):F1} GB";
        }
        else if (totalBytes > 1024L * 1024L)
        {
            IndexedVolume = $"{totalBytes / (1024.0 * 1024.0):F1} MB";
        }
        else
        {
            IndexedVolume = $"{Math.Max(0, totalBytes / 1024.0):F0} KB";
        }

        bool isEs = AppServices.Loc.IsSpanish;
        int inProgress = Books.Count(b => b.ReadingPosition > 0 && !b.IsCompleted);
        int completed = Books.Count(b => b.IsCompleted);
        ReadingTimeTotal = inProgress > 0 || completed > 0
            ? (isEs ? $"{inProgress} en curso · {completed} leídos" : $"{inProgress} in progress · {completed} read")
            : (isEs ? "Sin lecturas aún" : "No readings yet");

        int readPages = Books.Sum(b => Math.Max(0, b.CurrentPage - 1));
        ReadingPace = readPages > 0 
            ? (isEs ? $"{readPages} págs. leídas" : $"{readPages} pages read") 
            : (isEs ? "0 págs." : "0 pages");

        QuickScanStatus = isEs ? "Biblioteca local lista" : "Local library ready";
    }

    [RelayCommand]
    public void ResumeFeaturedBook()
    {
        if (FeaturedBook != null)
        {
            OnOpenBookRequested?.Invoke(FeaturedBook);
        }
    }

    [RelayCommand]
    public async Task ToggleFavoriteAsync(Book? book)
    {
        if (book == null) return;
        book.IsFavorite = !book.IsFavorite;
        await _bookRepository.UpdateAsync(book);
    }

    [RelayCommand]
    public async Task HideBookAsync(Book? book)
    {
        if (book == null) return;
        await _bookRepository.SetHiddenAsync(book.Id, true);
        await LoadBooksAsync();
    }

    [RelayCommand]
    public async Task RestoreBookAsync(Book? book)
    {
        if (book == null) return;
        await _bookRepository.SetHiddenAsync(book.Id, false);
        await LoadBooksAsync();
    }

    [RelayCommand]
    public async Task SearchCoverOnlineAsync(Book? book)
    {
        if (book == null) return;
        // Forzado: el clic manual ignora el enfriamiento de 24 h del modo automático
        await AppServices.OnlineCoverSearch.SearchCoverAsync(book, force: true);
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
    public async Task OpenContentHitAsync(PageTextHit? hit)
    {
        if (hit == null) return;
        var book = await _bookRepository.GetByIdAsync(hit.BookId);
        if (book != null)
        {
            OnOpenBookAtPageRequested?.Invoke(book, hit.PageIndex);
        }
    }

    public async Task AddCategoryAsync(string categoryName, string? coverPath = null)
    {
        if (string.IsNullOrWhiteSpace(categoryName)) return;

        var cat = new Category
        {
            Name = categoryName.Trim(),
            TargetType = ContentType.Manga,
            DisplayOrder = Categories.Count + 1,
            CoverPath = coverPath
        };

        await _categoryRepository.AddAsync(cat);
        await LoadCategoriesAsync();
    }

    public async Task UpdateCategoryAsync(Category category)
    {
        await _categoryRepository.UpdateAsync(category);
        await LoadCategoriesAsync();
    }

    public async Task AssignCategoryAsync(Book book, string? categoryId)
    {
        book.CategoryId = categoryId;
        await _bookRepository.UpdateAsync(book);
        if (SelectedCategory != null && SelectedCategory.Id != categoryId)
        {
            await LoadBooksAsync();
        }
    }

    [RelayCommand]
    public async Task DeleteCategoryAsync(Category? category)
    {
        if (category == null) return;
        await _categoryRepository.DeleteAsync(category.Id);
        if (SelectedCategory?.Id == category.Id)
        {
            SelectedCategory = null;
        }
        await LoadCategoriesAsync();
        await LoadBooksAsync();
    }

    public async Task ImportFolderAsync(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath)) return;

        var watched = await AppServices.SettingsRepository.GetWatchedFoldersAsync();
        if (!watched.Any(w => w.Path.Equals(folderPath, StringComparison.OrdinalIgnoreCase)))
        {
            await AppServices.SettingsRepository.AddWatchedFolderAsync(new WatchedFolder
            {
                Path = folderPath,
                Recursive = true
            });
            await AppServices.WatcherService.RefreshWatchersAsync();
        }

        await AppServices.ScannerService.ScanFolderAsync(folderPath, recursive: true, targetContentType: ContentType.Manga);
        await LoadBooksAsync();
        AppServices.WatcherService.NotifyLibraryChanged();
    }

    public async Task ImportFileAsync(string filePath)
    {
        if (Directory.Exists(filePath))
        {
            var folderDetection = await _detectionService.DetectFileAsync(filePath);
            if (folderDetection.Format != FormatType.ImageFolder)
            {
                await ImportFolderAsync(filePath);
                return;
            }
        }

        if (!File.Exists(filePath) && !Directory.Exists(filePath)) return;

        var detection = await _detectionService.DetectFileAsync(filePath);
        if (detection.Format == FormatType.Unknown) return;

        var fi = new FileInfo(filePath);
        var book = new Book
        {
            FilePath = filePath,
            FileName = fi.Name,
            FileSize = fi.Exists ? fi.Length : 0,
            DateAdded = DateTime.UtcNow,
            Format = detection.Format,
            ContentType = ContentType.Manga,
            Title = Path.GetFileNameWithoutExtension(fi.Name),
            QuickHash = _detectionService.ComputeQuickHash(filePath)
        };

        await AppServices.ScannerService.PopulateMetadataAsync(book);
        book.CoverPath = await _coverService.GetOrCreateCoverAsync(book);
        await _bookRepository.AddAsync(book);
        await LoadBooksAsync();
        AppServices.WatcherService.NotifyLibraryChanged();
    }
}
