using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using MangaReader.UI.Services;

namespace MangaReader.UI.ViewModels;

public partial class BookLibraryViewModel : ObservableObject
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

    [ObservableProperty]
    private Book? _featuredBook;

    [ObservableProperty]
    private bool _hasPdfBooks;

    private List<Book> _allPdfBooks = new();

    public IReadOnlyList<Book> GetPdfBooksSnapshot() => _allPdfBooks.ToList();

    [ObservableProperty]
    private string _totalTitlesText = "0 Títulos";

    public ObservableCollection<Book> Books { get; } = new();
    public ObservableCollection<Book> HeroItems { get; } = new();
    public ObservableCollection<Book> ContinueReadingBooks { get; } = new();
    public ObservableCollection<Category> Categories { get; } = new();

    [ObservableProperty]
    private int _heroSelectedIndex;

    public event Action<Book>? OnOpenBookRequested;
    public event Action? OnNavigateToSettingsRequested;

    /// <summary>Clic sobre el libro: abre su ficha de detalle en lugar del lector.</summary>
    public event Action<Book>? OnShowDetailRequested;

    public void ShowDetail(Book book) => OnShowDetailRequested?.Invoke(book);

    public BookLibraryViewModel()
    {
        _bookRepository = AppServices.BookRepository;
        _categoryRepository = AppServices.CategoryRepository;
        _detectionService = AppServices.DetectionService;
        _coverService = AppServices.CoverService;
        AppServices.Loc.LanguageChanged += () => { _ = LoadBooksAsync(); };
    }

    [RelayCommand]
    public async Task InitializeAsync()
    {
        await LoadCategoriesAsync();
        await LoadBooksAsync();
    }

    public async Task LoadCategoriesAsync()
    {
        var cats = await _categoryRepository.GetAllAsync(ContentType.Book);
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
    public void RequestNavigateToSettings()
    {
        OnNavigateToSettingsRequested?.Invoke();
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
                list = await _bookRepository.SearchAsync(SearchText, ContentType.Book, SelectedCategory?.Id);
            }
            else
            {
                list = await _bookRepository.GetAllAsync(ContentType.Book, includeHidden: showHidden);
            }

            if (!showHidden)
            {
                _allPdfBooks = list.Where(b => b.Format == FormatType.Pdf).ToList();
                HasPdfBooks = _allPdfBooks.Count > 0;
            }

            if (SelectedFilter == "EPUB")
            {
                list = list.Where(b => b.Format == FormatType.Epub).ToList();
            }
            else if (SelectedFilter == "PDF")
            {
                list = list.Where(b => b.Format == FormatType.Pdf).ToList();
            }
            else if (SelectedFilter == "En curso")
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

            // Relleno automático en línea (OpenLibrary/Google Books) si hay internet
            var snapshot = list.ToList();
            _ = Task.Run(() => AppServices.OnlineCoverSearch.EnqueueMissingCoversAsync(snapshot));

            // Poblar carrusel Hero (hasta 5 libros: en curso -> favoritos -> añadidos recientes)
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

            ShowFeaturedBanner = FeaturedBook != null && !hasFilter;
            ShowContinueReading = ContinueReadingBooks.Count > 0 && !hasFilter;

            bool isEs = AppServices.Loc.IsSpanish;
            TotalTitlesText = isEs ? $"{Books.Count} Títulos" : $"{Books.Count} Titles";

            HasBooks = Books.Count > 0;
            HasNoBooks = Books.Count == 0;
            IsEmptyLibrary = Books.Count == 0 && !hasFilter;
            IsEmptySearch = Books.Count == 0 && hasFilter;

            if (IsSearching)
            {
                EmptySearchMessage = isEs
                    ? $"No se encontraron libros que coincidan con \"{SearchText}\"."
                    : $"No books found matching \"{SearchText}\".";
            }
            else if (SelectedCategory != null)
            {
                EmptySearchMessage = isEs
                    ? $"No se encontraron libros en la categoría \"{SelectedCategory.Name}\"."
                    : $"No books found in category \"{SelectedCategory.Name}\".";
            }
            else if (SelectedFilter != "Todos")
            {
                EmptySearchMessage = isEs
                    ? $"No se encontraron libros con el filtro \"{SelectedFilter}\"."
                    : $"No books found with filter \"{SelectedFilter}\".";
            }
            else
            {
                EmptySearchMessage = isEs
                    ? "No hay libros disponibles en este momento."
                    : "No books available at this moment.";
            }
        }
        finally
        {
            IsLoading = false;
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

    public async Task AddCategoryAsync(string categoryName, string? coverPath = null)
    {
        if (string.IsNullOrWhiteSpace(categoryName)) return;

        var cat = new Category
        {
            Name = categoryName.Trim(),
            TargetType = ContentType.Book,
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

        await AppServices.ScannerService.ScanFolderAsync(folderPath, recursive: true, targetContentType: ContentType.Book);
        await LoadBooksAsync();
        AppServices.WatcherService.NotifyLibraryChanged();
    }

    public async Task ImportFileAsync(string filePath)
    {
        if (Directory.Exists(filePath))
        {
            await ImportFolderAsync(filePath);
            return;
        }

        if (!File.Exists(filePath)) return;

        var detection = await _detectionService.DetectFileAsync(filePath);
        if (detection.Format != FormatType.Epub && detection.Format != FormatType.Pdf) return;

        var fi = new FileInfo(filePath);
        var book = new Book
        {
            FilePath = filePath,
            FileName = fi.Name,
            FileSize = fi.Length,
            DateAdded = DateTime.UtcNow,
            Format = detection.Format,
            ContentType = ContentType.Book,
            Title = Path.GetFileNameWithoutExtension(fi.Name),
            QuickHash = _detectionService.ComputeQuickHash(filePath)
        };

        await AppServices.ScannerService.PopulateMetadataAsync(book);
        book.CoverPath = await _coverService.GetOrCreateCoverAsync(book);
        await _bookRepository.AddAsync(book);
        await LoadBooksAsync();
        AppServices.WatcherService.NotifyLibraryChanged();
    }

    public void ResumeFeaturedBook()
    {
        if (FeaturedBook != null)
        {
            OnOpenBookRequested?.Invoke(FeaturedBook);
        }
    }
}
