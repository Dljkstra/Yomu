using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MangaReader.Domain.Common;
using MangaReader.Domain.Models;
using MangaReader.UI.Common;
using MangaReader.UI.Services;

namespace MangaReader.UI.ViewModels;

/// <summary>Fila de metadatos (etiqueta + valor) para la sección Información de la ficha.</summary>
public sealed record DetailRow(string Label, string Value);

/// <summary>
/// Ficha de detalle de un manga/libro: portada a sangre con velo, badges,
/// progreso, acciones de lectura y opciones de biblioteca.
/// </summary>
public partial class BookDetailViewModel : ObservableObject
{
    [ObservableProperty]
    private Book? _current;

    [ObservableProperty]
    private bool _isLastSession;

    [ObservableProperty]
    private string _actionLabel = "COMENZAR LECTURA";

    [ObservableProperty]
    private string _authorLine = string.Empty;

    [ObservableProperty]
    private string _progressDetailText = string.Empty;

    [ObservableProperty]
    private string _resumeLine = string.Empty;

    [ObservableProperty]
    private string _timeRemainingText = string.Empty;

    [ObservableProperty]
    private bool _hasReadingProgress;

    [ObservableProperty]
    private string _fileSizeText = string.Empty;

    [ObservableProperty]
    private string _chapterProgressText = string.Empty;

    /// <summary>Portadas del estante conmutador rápido (esquina del hero).</summary>
    public ObservableCollection<Book> ShelfItems { get; } = new();

    /// <summary>Fila a fila de la tarjeta Información.</summary>
    public ObservableCollection<DetailRow> InfoRows { get; } = new();

    /// <summary>MainPage pide abrir el lector correspondiente (manga o EPUB).</summary>
    public event Action<Book>? RequestOpenReader;

    /// <summary>La ficha solicita volver a la vista anterior.</summary>
    public event Action? RequestClose;

    /// <summary>Identificador de secuencia para cancelar operaciones asíncronas desfasadas si el usuario abre otro título.</summary>
    protected int _currentOperationId;

    public BookDetailViewModel()
    {
        AppServices.Loc.LanguageChanged += () =>
        {
            RefreshDerived();
            RebuildInfoRows();
        };
    }

    /// <summary>Limpia completamente el estado de la ficha para evitar que queden datos del libro anterior en pantalla.</summary>
    public virtual void Reset()
    {
        Interlocked.Increment(ref _currentOperationId);
        Current = null;
        IsLastSession = false;
        AuthorLine = string.Empty;
        ProgressDetailText = string.Empty;
        ResumeLine = string.Empty;
        TimeRemainingText = string.Empty;
        HasReadingProgress = false;
        FileSizeText = string.Empty;
        ChapterProgressText = string.Empty;
        ShelfItems.Clear();
        InfoRows.Clear();
        AvailableCategories.Clear();
    }

    /// <summary>Carga un libro en la ficha; shelf da contexto al conmutador rápido.</summary>
    public virtual async Task SetBookAsync(Book book, IEnumerable<Book>? shelfContext = null)
    {
        int opId = Interlocked.Increment(ref _currentOperationId);
        Current = book;
        IsLastSession = book.LastRead.HasValue
            && shelfContext != null
            && shelfContext.OrderByDescending(b => b.LastRead ?? DateTime.MinValue).FirstOrDefault()?.Id == book.Id;

        // Cargar inmediatamente las categorías disponibles para el tipo de contenido
        await LoadCategoriesAsync();
        if (opId != _currentOperationId) return;

        // Inmediatamente derivar campos y reconstruir UI de forma sincrónica para que la vista
        // nunca muestre los datos del libro anterior mientras los procesos asíncronos trabajan.
        RefreshDerived();
        RebuildInfoRows();
        RebuildShelf(shelfContext, book);

        // Relleno diferido: libros añadidos antes sin metadatos (autor/descripción/páginas)
        if (NeedsMetadata(book))
        {
            try
            {
                await AppServices.ScannerService.PopulateMetadataAsync(book);
                if (opId != _currentOperationId) return;
                await AppServices.BookRepository.UpdateAsync(book);
            }
            catch { /* sin metadatos: la ficha muestra lo que haya */ }
        }
        if (opId != _currentOperationId) return;

        // Auto-corregir sinopsis heredadas que siguen en Markdown crudo (enlaces,
        // **negrita**, reglas ___): se limpian y persisten aquí mismo, sin depender
        // de la red. Los proveedores ya entregan datos nuevos limpios al enriquecer.
        if (SynopsisSanitizer.LooksLikeRawMarkdown(book.Description))
        {
            string? cleaned = SynopsisSanitizer.Clean(book.Description);
            if (!string.IsNullOrWhiteSpace(cleaned))
            {
                book.Description = cleaned;
                try { await AppServices.BookRepository.UpdateAsync(book); }
                catch { /* persistencia opcional: la ficha ya muestra el texto limpio */ }
            }
        }
        if (opId != _currentOperationId) return;

        // Un PDF de manga no arrastra metadatos propios: enriquecer desde
        // MangaDex/AniList (portada + sinopsis + autor + género). Respeta el
        // enfriamiento de 24 h y falla rápido si no hay red.
        if (book.ContentType == ContentType.Manga && NeedsMetadata(book))
        {
            try
            {
                await AppServices.OnlineCoverSearch.SearchCoverAsync(book, force: false);
            }
            catch { /* sin conexión o sin coincidencia fiable */ }
        }
        if (opId != _currentOperationId) return;

        // Asegurar portada local antes de pintar el hero (no crítico)
        if (string.IsNullOrEmpty(book.CoverPath) || !File.Exists(book.CoverPath))
        {
            try
            {
                book.CoverPath = await AppServices.CoverService.GetOrCreateCoverAsync(book);
                if (opId != _currentOperationId) return;
                if (!string.IsNullOrEmpty(book.CoverPath))
                    await AppServices.BookRepository.UpdateAsync(book);
            }
            catch { /* el placeholder cubre la ausencia */ }
        }
        if (opId != _currentOperationId) return;

        await LoadCategoriesAsync();
        if (opId != _currentOperationId) return;

        RefreshDerived();
        RebuildInfoRows();
        RebuildShelf(shelfContext, book);
    }

    private static bool NeedsMetadata(Book book)
        => string.IsNullOrWhiteSpace(book.Author) && string.IsNullOrWhiteSpace(book.Description);

    /// <summary>Conmuta a otro título desde el estante del hero.</summary>
    public virtual Task SwitchToAsync(Book book)
    {
        var shelf = ShelfItems.Count > 0 ? ShelfItems.ToList() : new List<Book> { book };
        return SetBookAsync(book, shelf);
    }

    /// <summary>Permite a los derivados disparar la apertura del lector.</summary>
    protected void RaiseRequestOpenReader(Book book) => RequestOpenReader?.Invoke(book);

    partial void OnCurrentChanged(Book? value) => RefreshDerived();

    protected virtual void RefreshDerived()
    {
        var b = Current;
        if (b == null) return;

        var authorParts = new[] { b.Author, b.Artist, b.Publisher }
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(2);
        AuthorLine = string.Join(" / ", authorParts).ToUpperInvariant();

        bool isEs = AppServices.Loc.IsSpanish;
        ActionLabel = b.IsCompleted 
            ? (isEs ? "VOLVER A LEER" : "READ AGAIN")
            : b.ReadingPosition > 0 
                ? (isEs ? "REANUDAR LECTURA" : "RESUME READING")
                : (isEs ? "COMENZAR LECTURA" : "START READING");

        ProgressDetailText = b.TotalPages > 1
            ? (b.Chapter.HasValue ? (isEs ? $"Capítulo {b.Chapter.Value:0.#} · " : $"Chapter {b.Chapter.Value:0.#} · ") : "") 
              + (isEs ? $"Página {b.CurrentPage} de {b.TotalPages}" : $"Page {b.CurrentPage} of {b.TotalPages}")
            : (isEs ? "Sin empezar" : "Not started");

        // El panel de progreso solo tiene sentido con paginación conocida
        HasReadingProgress = b.TotalPages > 1 && (b.ReadingPosition > 0 || b.LastRead.HasValue);
        FileSizeText = FormatFileSize(b.FileSize);

        // "Continuar desde …" + estimación de tiempo restante (~1 min/página)
        ResumeLine = !HasReadingProgress || b.TotalPages <= 1
            ? string.Empty
            : b.Chapter.HasValue
                ? (isEs ? $"Continuar desde el capítulo {b.Chapter.Value:0.#} · página {b.CurrentPage}" : $"Continue from chapter {b.Chapter.Value:0.#} · page {b.CurrentPage}")
                : (isEs ? $"Continuar desde la página {b.CurrentPage} de {b.TotalPages}" : $"Continue from page {b.CurrentPage} of {b.TotalPages}");

        TimeRemainingText = b.TotalPages > 1 && b.ReadingPosition > 0 && !b.IsCompleted
            ? FormatRemaining(b.TotalPages - b.CurrentPage, isEs)
            : string.Empty;

        // Texto para la barra de progreso del manga: "Progreso: X%"
        ChapterProgressText = isEs 
            ? $"Progreso: {b.FormattedProgress}"
            : $"Progress: {b.FormattedProgress}";
    }

    private static string FormatRemaining(int pages, bool isEs)
    {
        if (pages <= 0) return isEs ? "Terminado" : "Finished";
        int mins = Math.Max(1, pages);
        if (isEs)
        {
            return mins < 60
                ? $"Quedan {mins} min para terminar"
                : $"Quedan {mins / 60} h {mins % 60:00} min para terminar";
        }
        else
        {
            return mins < 60
                ? $"{mins} min left to finish"
                : $"{mins / 60} h {mins % 60:00} min left to finish";
        }
    }

    private void RebuildShelf(IEnumerable<Book>? shelfContext, Book current)
    {
        ShelfItems.Clear();
        if (shelfContext == null) return;

        var shelf = shelfContext
            .Where(b => !b.IsHidden && !b.IsMissing && b.Id != current.Id)
            .OrderByDescending(b => b.LastRead ?? DateTime.MinValue)
            .ThenByDescending(b => b.DateAdded)
            .Take(5)
            .ToList();

        ShelfItems.Add(current);
        foreach (var b in shelf) ShelfItems.Add(b);
    }

    private static string FormatFileSize(long bytes) => bytes switch
    {
        <= 0 => "—",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        < 1024 * 1024 * 1024 => $"{bytes / (1024.0 * 1024):0.#} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):0.##} GB"
    };

    protected virtual void RebuildInfoRows()
    {
        InfoRows.Clear();
        var b = Current;
        if (b == null) return;

        bool isEs = AppServices.Loc.IsSpanish;
        var relative = new LastReadToRelativeConverter();
        void Add(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value) && value != "—")
                InfoRows.Add(new DetailRow(label, value));
        }

        Add(isEs ? "Autor" : "Author", b.Author);
        Add(isEs ? "Artista" : "Artist", b.Artist);
        Add(isEs ? "Editorial" : "Publisher", b.Publisher);
        Add(isEs ? "Serie" : "Series", b.Series);
        Add(isEs ? "Volumen" : "Volume", b.Volume?.ToString());
        Add(isEs ? "Género" : "Genre", b.Genre);
        Add(isEs ? "Idioma" : "Language", b.Language);
        Add(isEs ? "Formato" : "Format", $"{b.Format}");
        Add(isEs ? "Tamaño" : "Size", FormatFileSize(b.FileSize));
        Add(isEs ? "Páginas" : "Pages", b.TotalPages > 1 ? b.TotalPages.ToString() : null);
        Add(isEs ? "Añadido" : "Added", b.DateAdded.ToString(isEs ? "dd/MM/yyyy" : "yyyy-MM-dd"));
        if (b.LastRead.HasValue)
            Add(isEs ? "Última sesión" : "Last session", (string)relative.Convert(b.LastRead.Value, typeof(string), null!, "es")!);
        if (!string.IsNullOrEmpty(b.CategoryId))
        {
            var cat = AvailableCategories.FirstOrDefault(c => c.Id == b.CategoryId);
            if (cat != null)
                Add(isEs ? "Categoría" : "Category", cat.Name);
        }
        Add(isEs ? "Etiquetas" : "Tags", b.Tags);
    }

    public ObservableCollection<Category> AvailableCategories { get; } = new();

    public async Task LoadCategoriesAsync()
    {
        var b = Current;
        if (b == null) return;
        var cats = await AppServices.CategoryRepository.GetAllAsync(b.ContentType);
        AvailableCategories.Clear();
        foreach (var c in cats) AvailableCategories.Add(c);
    }

    public virtual async Task SetCategoryAsync(string? categoryId)
    {
        var b = Current;
        if (b == null) return;
        b.CategoryId = categoryId;
        await AppServices.BookRepository.UpdateAsync(b);
        RebuildInfoRows();
    }

    public async Task MoveToOtherLibraryAsync()
    {
        var b = Current;
        if (b == null) return;
        b.ContentType = b.ContentType == ContentType.Manga ? ContentType.Book : ContentType.Manga;
        b.CategoryId = null;
        await AppServices.BookRepository.UpdateAsync(b);
        RequestClose?.Invoke();
    }

    public void RefreshInfoRows() => RebuildInfoRows();

    // ------- Acciones -------

    public void OpenCurrent()
    {
        if (Current != null) RequestOpenReader?.Invoke(Current);
    }

    public void GoBack() => RequestClose?.Invoke();

    public async Task ToggleFavoriteAsync()
    {
        if (Current == null) return;
        Current.IsFavorite = !Current.IsFavorite;
        await AppServices.BookRepository.UpdateAsync(Current);
    }

    public async Task ResetProgressAsync()
    {
        var b = Current;
        if (b == null) return;
        b.CurrentPage = 1;
        b.ReadingPosition = 0;
        b.LastRead = null;
        await AppServices.BookRepository.UpdateAsync(b);
        RefreshDerived();
    }

    public async Task SearchCoverOnlineAsync()
    {
        if (Current == null) return;
        await AppServices.OnlineCoverSearch.SearchCoverAsync(Current, force: true);
    }

    public async Task SetCustomCoverAsync(string sourceImagePath)
    {
        var b = Current;
        if (b == null || string.IsNullOrEmpty(sourceImagePath)) return;
        try
        {
            string dest = await AppServices.CoverService.SetCustomCoverAsync(b.Id, sourceImagePath);
            b.CoverPath = dest;
            await AppServices.BookRepository.UpdateAsync(b);
        }
        catch { /* mantener la portada anterior */ }
    }

    public async Task HideAsync()
    {
        var b = Current;
        if (b == null) return;
        await AppServices.BookRepository.SetHiddenAsync(b.Id, true);
        RequestClose?.Invoke();
    }

    public async Task DeleteAsync()
    {
        var b = Current;
        if (b == null) return;
        await AppServices.BookRepository.DeleteAsync(b.Id);
        RequestClose?.Invoke();
    }
}
