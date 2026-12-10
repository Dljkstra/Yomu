using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using MangaReader.UI.Services;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace MangaReader.UI.ViewModels;

public partial class MangaReaderViewModel : ObservableObject
{
    private readonly IBookRepository _bookRepository;
    private IMangaReaderEngine? _engine;
    private Book? _currentBook;
    private DateTime _sessionStartUtc;
    private int _sessionStartPage;

    // Cancelación de renderizados: al pasar páginas rápido se descarta el render obsoleto
    private CancellationTokenSource? _renderCts;
    private CancellationTokenSource? _preloadCts;
    // Guardado de progreso con debounce: evita una escritura SQLite por cada página pasada
    private CancellationTokenSource? _saveDebounceCts;
    // Indexado OCR en segundo plano (optimista, cancelable al cerrar)
    private CancellationTokenSource? _ocrCts;

    // Caché LRU de ImageSource pre-decodificados (solo se accede desde el hilo de UI)
    private const int MaxDecodedCacheCount = 5;
    private readonly Dictionary<(int Page, MangaImageFilter Filter, bool Crop), ImageSource> _decodedCache = new();
    private readonly LinkedList<(int Page, MangaImageFilter Filter, bool Crop)> _decodedLru = new();
    private readonly Dictionary<(int Page, MangaImageFilter Filter, bool Crop), Task<ImageSource?>> _inFlightDecode = new();

    [ObservableProperty]
    private int _currentPage = 1;

    [ObservableProperty]
    private int _totalPages = 1;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private ReadingDirection _direction = ReadingDirection.RightToLeft;

    [ObservableProperty]
    private ReaderViewMode _viewMode = ReaderViewMode.SinglePage;

    [ObservableProperty]
    private bool _isHudVisible = true;

    [ObservableProperty]
    private bool _isFullScreen = false;

    [ObservableProperty]
    private ImageSource? _primaryImage;

    [ObservableProperty]
    private ImageSource? _secondaryImage;

    [ObservableProperty]
    private bool _showSecondaryImage = false;

    // Imágenes ya asignadas al orden físico izquierda/derecha según la dirección de lectura
    [ObservableProperty]
    private ImageSource? _leftImage;

    [ObservableProperty]
    private ImageSource? _rightImage;

    [ObservableProperty]
    private MangaImageFilter _activeFilter = MangaImageFilter.None;

    public ObservableCollection<Bookmark> Bookmarks { get; } = new();

    [ObservableProperty]
    private bool _isCurrentPageBookmarked = false;

    [ObservableProperty]
    private double _zoomFactor = 1.0;

    [ObservableProperty]
    private bool _isLoading = false;

    // Búsqueda de contenido OCR dentro del libro abierto
    [ObservableProperty]
    private string _inBookQuery = string.Empty;

    [ObservableProperty]
    private ObservableCollection<PageTextHit> _searchHits = new();

    [ObservableProperty]
    private bool _isIndexing = false;

    [ObservableProperty]
    private string _indexStatus = string.Empty;

    [ObservableProperty]
    private bool _hasSearched = false;

    [ObservableProperty]
    private bool _isSearchOpen = false;

    public bool IsVerticalMode => Direction == ReadingDirection.Vertical;

    public bool ShowSingleImage => !ShowSecondaryImage && !IsVerticalMode;

    public bool ShowPairImages => ShowSecondaryImage && !IsVerticalMode;

    public string DirectionLabel
    {
        get
        {
            bool isEs = AppServices.Loc.IsSpanish;
            return Direction switch
            {
                ReadingDirection.RightToLeft => "RTL (Manga)",
                ReadingDirection.LeftToRight => isEs ? "LTR (Occidental)" : "LTR (Western)",
                _ => "Vertical (Webtoon)"
            };
        }
    }

    public string ViewModeLabel
    {
        get
        {
            bool isEs = AppServices.Loc.IsSpanish;
            return ViewMode == ReaderViewMode.DoublePage 
                ? (isEs ? "2 Págs" : "2 Pages") 
                : (isEs ? "1 Pág" : "1 Page");
        }
    }

    /// <summary>OCR disponible en el sistema: si es false, la búsqueda de contenido se oculta.</summary>
    public bool OcrAvailable => AppServices.PageTextIndex.IsAvailable;

    public event Action? OnCloseRequested;
    public event Action<bool>? OnFullScreenToggleRequested;

    public MangaReaderViewModel()
    {
        _bookRepository = AppServices.BookRepository;
        AppServices.Loc.LanguageChanged += () =>
        {
            OnPropertyChanged(nameof(DirectionLabel));
            OnPropertyChanged(nameof(ViewModeLabel));
        };
    }

    public async Task OpenBookAsync(Book book, int? jumpToPage = null)
    {
        _currentBook = book;
        Title = book.Title;
        Direction = book.ReadingDirection;
        ViewMode = book.ViewMode;

        _renderCts?.Cancel();
        _renderCts?.Dispose();
        _renderCts = null;

        _preloadCts?.Cancel();
        _preloadCts?.Dispose();
        _preloadCts = null;

        _ocrCts?.Cancel();
        _ocrCts?.Dispose();
        _ocrCts = new CancellationTokenSource();

        // Limpiar estado visual previo para no mostrar páginas del libro anterior si falla la carga
        ClearDecodedCache();
        PrimaryImage = null;
        SecondaryImage = null;
        ShowSecondaryImage = false;
        Bookmarks.Clear();
        IsCurrentPageBookmarked = false;
        IsLoading = true;

        // Nuevo libro: se limpia la búsqueda anterior
        InBookQuery = string.Empty;
        SearchHits = new ObservableCollection<PageTextHit>();
        HasSearched = false;
        IsIndexing = false;
        IndexStatus = string.Empty;
        IsSearchOpen = false;

        _engine?.Dispose();
        _engine = AppServices.CreateMangaEngine(book.FilePath);

        bool loaded;
        try
        {
            loaded = await _engine.LoadAsync(book.FilePath);
        }
        catch
        {
            loaded = false;
        }

        if (!loaded)
        {
            IsLoading = false;
            return;
        }

        TotalPages = Math.Max(1, _engine.TotalPages);
        CurrentPage = jumpToPage.HasValue
            ? Math.Clamp(jumpToPage.Value, 1, TotalPages)
            : Math.Clamp(book.CurrentPage, 1, TotalPages);
        book.TotalPages = _engine.TotalPages;

        ScrollOffset = book.ScrollOffset;
        PendingRestoreScrollOffset = book.ScrollOffset > 0 ? book.ScrollOffset : null;
        _sessionStartUtc = DateTime.UtcNow;
        _sessionStartPage = CurrentPage;

        await LoadBookmarksAsync();
        await RenderCurrentPageAsync();
    }

    [ObservableProperty]
    private bool _autoCropBorders = false;

    public double CropScale => 1.0;

    public string AutoCropLabel => AutoCropBorders
        ? (Services.AppServices.Loc.IsSpanish ? "Recorte ON" : "Crop ON")
        : (Services.AppServices.Loc.IsSpanish ? "Recorte" : "Crop");

    [RelayCommand]
    public void ToggleAutoCropBorders()
    {
        AutoCropBorders = !AutoCropBorders;
        OnPropertyChanged(nameof(CropScale));
        OnPropertyChanged(nameof(AutoCropLabel));
        ClearDecodedCache();
        _ = RenderCurrentPageAsync();
    }

    private int PageStep => ViewMode == ReaderViewMode.DoublePage && !IsVerticalMode ? (ShowSecondaryImage ? 2 : 1) : 1;

    [ObservableProperty]
    private double _scrollOffset = 0.0;

    public double? PendingRestoreScrollOffset { get; set; }

    public void UpdateScrollPosition(double verticalOffset)
    {
        ScrollOffset = verticalOffset;
        if (_currentBook != null)
        {
            _currentBook.ScrollOffset = verticalOffset;
            ScheduleProgressSave();
        }
    }

    [RelayCommand]
    public async Task NextPageAsync()
    {
        if (_engine == null) return;

        int step = PageStep;
        int target = Math.Min(CurrentPage + step, TotalPages);
        if (target == CurrentPage) return;

        ScrollOffset = 0.0;
        PendingRestoreScrollOffset = null;
        if (_currentBook != null) _currentBook.ScrollOffset = 0.0;

        CurrentPage = target;
        await RenderCurrentPageAsync();
        ScheduleProgressSave();
    }

    [RelayCommand]
    public async Task PreviousPageAsync()
    {
        if (_engine == null) return;

        int step = PageStep;
        int target = Math.Max(CurrentPage - step, 1);
        if (target == CurrentPage) return;

        ScrollOffset = 0.0;
        PendingRestoreScrollOffset = null;
        if (_currentBook != null) _currentBook.ScrollOffset = 0.0;

        CurrentPage = target;
        await RenderCurrentPageAsync();
        ScheduleProgressSave();
    }

    [RelayCommand]
    public async Task GoToPageAsync(int page)
    {
        if (_engine == null) return;

        int target = Math.Clamp(page, 1, TotalPages);

        ScrollOffset = 0.0;
        PendingRestoreScrollOffset = null;
        if (_currentBook != null) _currentBook.ScrollOffset = 0.0;

        CurrentPage = target;
        await RenderCurrentPageAsync();
        ScheduleProgressSave();
    }

    [RelayCommand]
    public Task GoToFirstPageAsync() => GoToPageAsync(1);

    [RelayCommand]
    public Task GoToLastPageAsync() => GoToPageAsync(TotalPages);

    partial void OnDirectionChanged(ReadingDirection value)
    {
        OnPropertyChanged(nameof(IsVerticalMode));
        OnPropertyChanged(nameof(DirectionLabel));
        UpdateSideImages();
    }

    partial void OnViewModeChanged(ReaderViewMode value)
    {
        OnPropertyChanged(nameof(ViewModeLabel));
    }

    partial void OnPrimaryImageChanged(ImageSource? value) => UpdateSideImages();
    partial void OnSecondaryImageChanged(ImageSource? value) => UpdateSideImages();
    partial void OnShowSecondaryImageChanged(bool value) => UpdateSideImages();

    [RelayCommand]
    public void ToggleDirection()
    {
        Direction = Direction switch
        {
            ReadingDirection.RightToLeft => ReadingDirection.LeftToRight,
            ReadingDirection.LeftToRight => ReadingDirection.Vertical,
            _ => ReadingDirection.RightToLeft
        };

        if (_currentBook != null)
        {
            _currentBook.ReadingDirection = Direction;
            _ = _bookRepository.UpdateAsync(_currentBook);
        }

        _ = RenderCurrentPageAsync();
    }

    [RelayCommand]
    public async Task ToggleViewModeAsync()
    {
        ViewMode = ViewMode == ReaderViewMode.SinglePage
            ? ReaderViewMode.DoublePage
            : ReaderViewMode.SinglePage;

        if (_currentBook != null)
        {
            _currentBook.ViewMode = ViewMode;
            _ = _bookRepository.UpdateAsync(_currentBook);
        }

        await RenderCurrentPageAsync();
    }

    [RelayCommand]
    public void ZoomIn() => ZoomFactor = Math.Clamp(ZoomFactor * 1.25, 1.0, 5.0);

    [RelayCommand]
    public void ZoomOut() => ZoomFactor = Math.Clamp(ZoomFactor / 1.25, 1.0, 5.0);

    [RelayCommand]
    public void ResetZoom() => ZoomFactor = 1.0;

    [RelayCommand]
    public void ToggleHud()
    {
        IsHudVisible = !IsHudVisible;
    }

    [RelayCommand]
    public void ToggleFullScreen()
    {
        IsFullScreen = !IsFullScreen;
        OnFullScreenToggleRequested?.Invoke(IsFullScreen);
    }

    [RelayCommand]
    public async Task CloseAsync()
    {
        _renderCts?.Cancel();
        _renderCts?.Dispose();
        _renderCts = null;

        _preloadCts?.Cancel();
        _preloadCts?.Dispose();
        _preloadCts = null;

        _ocrCts?.Cancel();
        _ocrCts?.Dispose();
        _ocrCts = null;

        await FlushOnAppExitAsync();

        if (IsFullScreen)
        {
            ToggleFullScreen();
        }

        _engine?.Dispose();
        _engine = null;

        ClearDecodedCache();
        PrimaryImage = null;
        SecondaryImage = null;
        ShowSecondaryImage = false;
        Bookmarks.Clear();

        OnCloseRequested?.Invoke();
    }

    public async Task FlushOnAppExitAsync()
    {
        if (_currentBook == null) return;
        try { await FlushProgressAsync(); } catch { }
        await RecordReadingSessionAsync();
        _currentBook = null;
    }

    private async Task RenderCurrentPageAsync()
    {
        if (_engine == null) return;

        // Descarta el render anterior si el usuario sigue pasando páginas
        _renderCts?.Cancel();
        var cts = new CancellationTokenSource();
        _renderCts = cts;
        var token = cts.Token;

        IsLoading = PrimaryImage == null;

        try
        {
            bool wantsPair = ViewMode == ReaderViewMode.DoublePage && !IsVerticalMode
                             && CurrentPage < TotalPages;

            var primaryTask = LoadBitmapAsync(CurrentPage, token);
            var secondaryTask = wantsPair ? LoadBitmapAsync(CurrentPage + 1, token) : Task.FromResult<ImageSource?>(null);

            // Carga en paralelo de ambas páginas: mitad de latencia en modo doble
            await Task.WhenAll(primaryTask, secondaryTask);

            if (token.IsCancellationRequested) return;

            var primary = primaryTask.Result;
            var secondary = secondaryTask.Result;

            bool showPair = wantsPair && secondary != null;

            PrimaryImage = primary;
            SecondaryImage = showPair ? secondary : null;
            ShowSecondaryImage = showPair;
            IsLoading = false;
            UpdateIsCurrentPageBookmarked();

            // Precarga optimista de las páginas adyacentes en el motor
            StartPreloading();

            // Indexado OCR de la página visible (segundo plano, optimista)
            ScheduleOcrIndexing();
        }
        catch (OperationCanceledException)
        {
            // Render descartado por uno más nuevo
        }
        catch
        {
            IsLoading = false;
        }
    }

    private void StartPreloading()
    {
        if (_engine == null) return;

        _preloadCts?.Cancel();
        _preloadCts?.Dispose();
        var cts = new CancellationTokenSource();
        _preloadCts = cts;
        var token = cts.Token;
        var engine = _engine;
        int forward = CurrentPage + PageStep;
        int prev = CurrentPage - 1;
        var filter = ActiveFilter;
        bool crop = AutoCropBorders;

        // 1. Pre-extraer bytes en segundo plano en el motor
        _ = Task.Run(async () =>
        {
            foreach (int page in new[] { forward, forward + 1, prev })
            {
                if (token.IsCancellationRequested) return;
                await engine.PreloadAsync(page, token);
            }
        }, token);

        // 2. Pre-decodificar ImageSource de las páginas siguientes en caché de UI para cambio instantáneo (<10 ms)
        _ = PredecodePagesAsync(new[] { forward, forward + 1, prev }, filter, crop, token);
    }

    private async Task PredecodePagesAsync(int[] pages, MangaImageFilter filter, bool crop, CancellationToken token)
    {
        foreach (int page in pages)
        {
            if (token.IsCancellationRequested || _engine == null) return;
            if (page < 1 || page > TotalPages) continue;
            var key = (page, filter, crop);
            if (_decodedCache.ContainsKey(key) || _inFlightDecode.ContainsKey(key)) continue;

            try
            {
                await GetOrDecodeBitmapAsync(page, filter, crop, token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch
            {
                // Pre-decodificación optimista: ignorar fallos individuales
            }
        }
    }

    private void ScheduleOcrIndexing()
    {
        if (_engine == null || _currentBook == null) return;
        var index = AppServices.PageTextIndex;
        if (!index.IsAvailable) return;

        var engine = _engine;
        string bookId = _currentBook.Id;
        int page = CurrentPage;
        var token = _ocrCts?.Token ?? CancellationToken.None;

        _ = Task.Run(async () =>
        {
            try { await index.IndexPageAsync(engine, bookId, page, token); }
            catch { /* el indexado es optimista: nunca interrumpe la lectura */ }
        }, token);
    }

    [RelayCommand]
    private async Task SearchBookAsync()
    {
        if (_currentBook == null) return;
        string q = InBookQuery?.Trim() ?? string.Empty;
        if (q.Length < 2)
        {
            SearchHits = new ObservableCollection<PageTextHit>();
            HasSearched = false;
            return;
        }

        var hits = await AppServices.PageTextRepository.SearchInBookAsync(_currentBook.Id, q);
        SearchHits = new ObservableCollection<PageTextHit>(hits);
        HasSearched = true;
    }

    partial void OnInBookQueryChanged(string value)
    {
        // Búsqueda automática al escribir (con umbrales para no saturar).
        if (!string.IsNullOrWhiteSpace(value) && value.Trim().Length >= 2)
        {
            _ = SearchBookAsync();
        }
    }

    [RelayCommand]
    public void ClearSearch()
    {
        InBookQuery = string.Empty;
        SearchHits = new ObservableCollection<PageTextHit>();
        HasSearched = false;
    }

    [RelayCommand]
    private async Task IndexWholeBookAsync()
    {
        if (_engine == null || _currentBook == null || IsIndexing) return;
        if (!AppServices.PageTextIndex.IsAvailable) return;

        IsIndexing = true;
        IndexStatus = "Indexando…";
        var progress = new Progress<IndexProgress>(p =>
            IndexStatus = $"Indexando… {p.Done}/{p.Total}");
        var token = _ocrCts?.Token ?? CancellationToken.None;
        var engine = _engine;
        string bookId = _currentBook.Id;
        int total = TotalPages;

        try
        {
            await AppServices.PageTextIndex.IndexBookAsync(engine, bookId, total, progress, token);
            IndexStatus = "Indexación completa";
            // Refresca la búsqueda si hay consulta activa para incluir las páginas nuevas.
            if (HasSearched) await SearchBookAsync();
        }
        catch (OperationCanceledException)
        {
            IndexStatus = "Indexación cancelada";
        }
        catch
        {
            IndexStatus = "Error al indexar";
        }
        finally
        {
            IsIndexing = false;
        }
    }

    [RelayCommand]
    private Task GoToHitAsync(PageTextHit? hit)
        => hit is null ? Task.CompletedTask : GoToPageAsync(hit.PageIndex);

    private void UpdateSideImages()
    {
        OnPropertyChanged(nameof(ShowSingleImage));
        OnPropertyChanged(nameof(ShowPairImages));

        if (ShowSecondaryImage && SecondaryImage != null)
        {
            if (Direction == ReadingDirection.RightToLeft)
            {
                // Manga: la página actual va a la derecha y la siguiente a la izquierda
                LeftImage = SecondaryImage;
                RightImage = PrimaryImage;
            }
            else
            {
                LeftImage = PrimaryImage;
                RightImage = SecondaryImage;
            }
        }
        else
        {
            LeftImage = PrimaryImage;
            RightImage = null;
        }
    }

    public async Task SetImageFilterAsync(MangaImageFilter filter)
    {
        if (ActiveFilter == filter) return;
        ActiveFilter = filter;
        await RenderCurrentPageAsync();
    }

    public async Task LoadBookmarksAsync()
    {
        if (_currentBook == null) return;
        var list = await AppServices.BookmarkRepository.GetForBookAsync(_currentBook.Id);
        Bookmarks.Clear();
        foreach (var b in list) Bookmarks.Add(b);
        UpdateIsCurrentPageBookmarked();
    }

    public void UpdateIsCurrentPageBookmarked()
    {
        IsCurrentPageBookmarked = Bookmarks.Any(b => b.PageNumber == CurrentPage);
    }

    [RelayCommand]
    public async Task ToggleBookmarkAsync()
    {
        if (_currentBook == null) return;
        await AppServices.BookmarkRepository.ToggleBookmarkAsync(_currentBook.Id, CurrentPage);
        await LoadBookmarksAsync();
    }

    public async Task SaveBookmarkAsync(int pageNumber, string? note)
    {
        if (_currentBook == null) return;
        await AppServices.BookmarkRepository.AddOrUpdateAsync(_currentBook.Id, pageNumber, string.IsNullOrWhiteSpace(note) ? null : note.Trim());
        await LoadBookmarksAsync();
    }

    public async Task RemoveBookmarkAsync(int pageNumber)
    {
        if (_currentBook == null) return;
        var bm = Bookmarks.FirstOrDefault(b => b.PageNumber == pageNumber);
        if (bm != null)
        {
            await DeleteBookmarkAsync(bm);
        }
    }

    public string? GetCurrentPageBookmarkNote()
    {
        return Bookmarks.FirstOrDefault(b => b.PageNumber == CurrentPage)?.Note;
    }

    [RelayCommand]
    public async Task DeleteBookmarkAsync(Bookmark? bm)
    {
        if (bm == null) return;
        await AppServices.BookmarkRepository.DeleteAsync(bm.Id);
        await LoadBookmarksAsync();
    }

    private Task<ImageSource?> LoadBitmapAsync(int pageIndex, CancellationToken token)
        => GetOrDecodeBitmapAsync(pageIndex, ActiveFilter, AutoCropBorders, token);

    private async Task<ImageSource?> GetOrDecodeBitmapAsync(int pageIndex, MangaImageFilter filter, bool crop, CancellationToken token)
    {
        if (_engine == null || pageIndex < 1 || pageIndex > TotalPages) return null;

        var key = (pageIndex, filter, crop);
        if (_decodedCache.TryGetValue(key, out var cached))
        {
            _decodedLru.Remove(key);
            _decodedLru.AddFirst(key);
            return cached;
        }

        if (_inFlightDecode.TryGetValue(key, out var existingTask))
        {
            return await existingTask;
        }

        var decodeTask = DecodeAndCacheAsync(key, token);
        _inFlightDecode[key] = decodeTask;
        try
        {
            return await decodeTask;
        }
        finally
        {
            if (_inFlightDecode.TryGetValue(key, out var current) && ReferenceEquals(current, decodeTask))
            {
                _inFlightDecode.Remove(key);
            }
        }
    }

    private async Task<ImageSource?> DecodeAndCacheAsync((int Page, MangaImageFilter Filter, bool Crop) key, CancellationToken token)
    {
        if (_engine == null) return null;
        var bytes = await _engine.GetPageBytesAsync(key.Page, token);
        if (bytes == null || bytes.Length == 0) return null;

        var img = await Services.MangaImageFilterService.ProcessImageAsync(bytes, key.Filter, key.Crop, token);
        if (img != null)
        {
            if (_decodedCache.ContainsKey(key))
            {
                _decodedLru.Remove(key);
            }
            _decodedCache[key] = img;
            _decodedLru.AddFirst(key);

            while (_decodedCache.Count > MaxDecodedCacheCount && _decodedLru.Last != null)
            {
                var oldest = _decodedLru.Last.Value;
                _decodedLru.RemoveLast();
                _decodedCache.Remove(oldest);
            }
        }
        return img;
    }

    private void ClearDecodedCache()
    {
        _decodedCache.Clear();
        _decodedLru.Clear();
        _inFlightDecode.Clear();
    }

    public void ScheduleProgressSave()
    {
        _saveDebounceCts?.Cancel();
        var cts = new CancellationTokenSource();
        _saveDebounceCts = cts;
        _ = DebouncedSaveAsync(cts.Token);
    }

    private async Task DebouncedSaveAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(1500, token);
            if (!token.IsCancellationRequested)
            {
                await SaveProgressAsync();
            }
        }
        catch (OperationCanceledException)
        {
            // El siguiente guardado o el cierre hará el flush
        }
    }

    private async Task FlushProgressAsync()
    {
        _saveDebounceCts?.Cancel();
        await SaveProgressAsync();
    }

    private async Task SaveProgressAsync()
    {
        if (_currentBook == null || TotalPages <= 0) return;

        double progress = ((double)CurrentPage / TotalPages) * 100.0;
        _currentBook.CurrentPage = CurrentPage;
        _currentBook.TotalPages = TotalPages;
        _currentBook.ReadingPosition = progress;
        _currentBook.ScrollOffset = ScrollOffset;

        await _bookRepository.UpdateProgressAsync(_currentBook.Id, CurrentPage, TotalPages, progress, null, ScrollOffset);
    }

    private async Task RecordReadingSessionAsync()
    {
        if (_currentBook == null) return;
        try
        {
            int seconds = (int)(DateTime.UtcNow - _sessionStartUtc).TotalSeconds;
            int pagesDelta = Math.Max(0, CurrentPage - _sessionStartPage);
            if (seconds >= 5)
            {
                await AppServices.ReadingStatsRepository.RecordSessionAsync(_currentBook.Id, seconds, pagesDelta);
            }
        }
        catch
        {
            // El registro de estadísticas nunca debe interrumpir el cierre del lector
        }
    }
}
