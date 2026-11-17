using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MangaReader.Domain.Models;
using MangaReader.UI.Services;

namespace MangaReader.UI.ViewModels;

/// <summary>
/// ViewModel de la ficha de manga: amplía BookDetailViewModel con el concepto
/// de "perfil de serie" que agrupa todos los capítulos poseídos del mismo manga.
/// </summary>
public partial class MangaDetailViewModel : BookDetailViewModel
{
    /// <summary>Capítulos (archivos) que pertenecen a la misma serie que el libro actual.</summary>
    public ObservableCollection<Book> Chapters { get; } = new();

    [ObservableProperty] private string _profileTitle = string.Empty;
    [ObservableProperty] private string _profileAuthor = string.Empty;
    [ObservableProperty] private string _profileDescription = string.Empty;
    [ObservableProperty] private string? _profileCoverPath;
    [ObservableProperty] private string _seriesName = string.Empty;
    [ObservableProperty] private int _totalChaptersOwned;
    [ObservableProperty] private int _totalPagesInSeries;
    [ObservableProperty] private string _chaptersSummaryText = string.Empty;
    [ObservableProperty] private string _readingTimeText = string.Empty;
    [ObservableProperty] private string _seriesFileSizeText = string.Empty;
    [ObservableProperty] private bool _hasChaptersList;
    [ObservableProperty] private double _seriesProgress;
    [ObservableProperty] private string _seriesProgressText = string.Empty;

    /// <summary>Serie solicitada desde el botón "Capítulos" para hacer scroll a la sección.</summary>
    public event Action? RequestScrollToChapters;

    public void ScrollToChapters() => RequestScrollToChapters?.Invoke();

    /// <summary>Solicitado desde el botón "Detalles" para hacer scroll a la ficha técnica.</summary>
    public event Action? RequestScrollToDetails;

    public void ScrollToDetails() => RequestScrollToDetails?.Invoke();

    public MangaDetailViewModel()
    {
        AppServices.Loc.LanguageChanged += () =>
        {
            if (Current != null)
            {
                RefreshDerived();
                RebuildInfoRows();
                _ = LoadProfileAsync(Current, _currentOperationId);
            }
        };
    }

    public override void Reset()
    {
        base.Reset();
        Chapters.Clear();
        ProfileTitle = string.Empty;
        ProfileAuthor = string.Empty;
        ProfileDescription = string.Empty;
        ProfileCoverPath = null;
        SeriesName = string.Empty;
        TotalChaptersOwned = 0;
        TotalPagesInSeries = 0;
        ChaptersSummaryText = string.Empty;
        ReadingTimeText = string.Empty;
        SeriesFileSizeText = string.Empty;
        HasChaptersList = false;
        SeriesProgress = 0;
        SeriesProgressText = string.Empty;
    }

    /// <summary>
    /// Carga el libro y, además, construye el perfil de serie agregando
    /// todos los capítulos en la misma serie (o con título normalizado equivalente).
    /// </summary>
    public override async Task SetBookAsync(Book book, IEnumerable<Book>? shelfContext = null)
    {
        int opId = Interlocked.Increment(ref _currentOperationId);

        // 1. Sincronización instantánea: muestra el ancla de inmediato y borra el manga previo
        ApplySynchronousAnchor(book);

        // 2. Ejecutar base (que también respeta _currentOperationId)
        await base.SetBookAsync(book, shelfContext);
        if (opId != _currentOperationId) return;

        // 3. Cargar perfil agrupado con capítulos hermanos
        await LoadProfileAsync(book, opId);
    }

    private void ApplySynchronousAnchor(Book anchor)
    {
        bool isEs = AppServices.Loc.IsSpanish;
        SeriesName = !string.IsNullOrWhiteSpace(anchor.Series)
            ? anchor.Series.Trim()
            : StripChapterNumbers(anchor.Title);
        ProfileTitle = !string.IsNullOrWhiteSpace(SeriesName) ? SeriesName : anchor.Title;
        ProfileAuthor = anchor.Author ?? anchor.Artist ?? string.Empty;
        ProfileDescription = anchor.Description ?? string.Empty;
        ProfileCoverPath = anchor.CoverPath;

        Chapters.Clear();
        Chapters.Add(anchor);
        TotalChaptersOwned = 1;
        HasChaptersList = true;
        TotalPagesInSeries = Math.Max(1, anchor.TotalPages);

        var capWord = isEs ? "capítulo" : "chapter";
        var pagWord = TotalPagesInSeries == 1 ? (isEs ? "página" : "page") : (isEs ? "páginas" : "pages");
        ChaptersSummaryText = $"1 {capWord} · {TotalPagesInSeries} {pagWord}";
        SeriesFileSizeText = FormatFileSizeStatic(anchor.FileSize);
        SeriesProgress = anchor.IsCompleted ? 100 : (anchor.ReadingPosition > 0 ? (double)anchor.ReadingPosition : 0);
        SeriesProgressText = string.Empty;
        ReadingTimeText = string.Empty;
    }

    public override Task SwitchToAsync(Book book)
    {
        var shelf = ShelfItems.Count > 0 ? ShelfItems.ToList() : new List<Book> { book };
        return SetBookAsync(book, shelf);
    }

    private async Task LoadProfileAsync(Book anchor, int opId)
    {
        try
        {
            var allManga = await AppServices.BookRepository.GetAllAsync(ContentType.Manga);
            if (opId != _currentOperationId) return;

            var key = SeriesKeyOf(anchor);
            var siblings = allManga
                .Where(b => !b.IsHidden && SeriesKeyOf(b) == key)
                .OrderBy(b => b.Chapter ?? 0)
                .ThenBy(b => b.Volume ?? 0)
                .ThenBy(b => b.Title, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (opId != _currentOperationId) return;

            Chapters.Clear();
            foreach (var s in siblings) Chapters.Add(s);

            TotalChaptersOwned = siblings.Count;
            // La sección "Capítulos" se muestra siempre que exista al menos un
            // capítulo poseído (aunque sea uno solo): el usuario quiere ver el
            // listado de lo que tiene, no solo cuando hay varios.
            HasChaptersList = siblings.Count >= 1;
            TotalPagesInSeries = siblings.Sum(b => Math.Max(1, b.TotalPages));

            // Perfil: título de serie (o título del ancla sin prefijo de capítulo),
            // autor/descripción/portada desde el primer capítulo que los tenga.
            SeriesName = !string.IsNullOrWhiteSpace(anchor.Series)
                ? anchor.Series.Trim()
                : InferSeriesFromTitle(siblings);

            ProfileTitle = !string.IsNullOrWhiteSpace(SeriesName) ? SeriesName : anchor.Title;

            ProfileAuthor = siblings
                .Select(b => b.Author)
                .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s))
                ?? siblings.Select(b => b.Artist).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s))
                ?? string.Empty;

            ProfileDescription = siblings
                .Select(b => b.Description)
                .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s))
                ?? string.Empty;

            // Portada: la del capítulo más reciente que tenga cover válida
            ProfileCoverPath = siblings
                .OrderByDescending(b => b.LastRead ?? b.DateAdded)
                .Select(b => b.CoverPath)
                .FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p));

            long totalBytes = siblings.Sum(b => b.FileSize);
            SeriesFileSizeText = FormatFileSizeStatic(totalBytes);

            // "14h 28m registradas" — estimación: 1 min/página leída
            int pagesRead = siblings.Sum(b =>
            {
                if (b.TotalPages <= 1) return b.LastRead.HasValue ? 1 : 0;
                return (int)Math.Round((double)b.CurrentPage);
            });
            ReadingTimeText = pagesRead > 0 ? FormatReadingTime(pagesRead) : string.Empty;

            bool isEs = AppServices.Loc.IsSpanish;
            var capWord = TotalChaptersOwned == 1 ? (isEs ? "capítulo" : "chapter") : (isEs ? "capítulos" : "chapters");
            var pagWord = TotalPagesInSeries == 1 ? (isEs ? "página" : "page") : (isEs ? "páginas" : "pages");
            ChaptersSummaryText = $"{TotalChaptersOwned} {capWord} · {TotalPagesInSeries} {pagWord}";

            int completed = siblings.Count(b => b.IsCompleted);
            int started = siblings.Count(b => b.ReadingPosition > 0 || b.LastRead.HasValue);
            SeriesProgress = siblings.Count == 0 ? 0 : (double)completed / siblings.Count * 100;
            SeriesProgressText = siblings.Count == 0
                ? string.Empty
                : isEs ? $"{completed}/{siblings.Count} capítulos leídos" : $"{completed}/{siblings.Count} chapters read";
        }
        catch
        {
            bool isEs = AppServices.Loc.IsSpanish;
            // Perfil degradado: al menos el propio libro
            Chapters.Clear();
            Chapters.Add(anchor);
            TotalChaptersOwned = 1;
            HasChaptersList = true;
            SeriesName = anchor.Series ?? anchor.Title;
            ProfileTitle = anchor.Title;
            ProfileAuthor = anchor.Author ?? string.Empty;
            ProfileDescription = anchor.Description ?? string.Empty;
            ProfileCoverPath = anchor.CoverPath;
            TotalPagesInSeries = Math.Max(1, anchor.TotalPages);
            ChaptersSummaryText = isEs ? "1 capítulo" : "1 chapter";
            SeriesFileSizeText = FormatFileSizeStatic(anchor.FileSize);
        }
    }

    /// <summary>
    /// Clave de agrupación: Series normalizada si existe; si no, el título
    /// sin el prefijo/sufijo de número de capítulo (e.g. "301-310 Black Clover" → "black clover").
    /// </summary>
    private static string SeriesKeyOf(Book b)
    {
        var raw = !string.IsNullOrWhiteSpace(b.Series) ? b.Series : StripChapterNumbers(b.Title);
        return Normalize(raw);
    }

    private static string StripChapterNumbers(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return string.Empty;
        // Elimina rangos/números de capítulo al inicio o final: "301-310 Black Clover", "Black Clover 301"
        var t = System.Text.RegularExpressions.Regex.Replace(title, @"^\s*\d+(\s*[-–]\s*\d+)?\s+", "");
        t = System.Text.RegularExpressions.Regex.Replace(t, @"\s+(?:c|cap|capítulo|chapter)?\s*\d+(\.\d+)?\s*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        t = System.Text.RegularExpressions.Regex.Replace(t, @"\s*(?:Tom|Tomo|Volume|Vol\.?)\s*\d+\s*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return t.Trim();
    }

    private static string Normalize(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;
        var trimmed = s.Trim();
        trimmed = System.Text.RegularExpressions.Regex.Replace(trimmed, @"[\s_\-–—:]+", " ");
        trimmed = trimmed.Replace("Cap.", "").Replace("Capítulo", "").Replace("Chapter", "");
        return trimmed.Trim().ToLowerInvariant();
    }

    private static string InferSeriesFromTitle(List<Book> siblings)
    {
        // Usa el título normalizado del primer capítulo (sin números) como nombre de serie
        var first = siblings.FirstOrDefault();
        if (first == null) return string.Empty;
        var stripped = StripChapterNumbers(first.Title);
        return string.IsNullOrWhiteSpace(stripped) ? first.Title : stripped;
    }

    private static string FormatReadingTime(int minutes)
    {
        bool isEs = AppServices.Loc.IsSpanish;
        if (minutes < 60) return isEs ? $"{minutes} min registrados" : $"{minutes} min logged";
        int h = minutes / 60, m = minutes % 60;
        if (isEs)
            return m == 0 ? $"{h}h registrados" : $"{h}h {m:00}m registrados";
        else
            return m == 0 ? $"{h}h logged" : $"{h}h {m:00}m logged";
    }

    private static string FormatFileSizeStatic(long bytes) => bytes switch
    {
        <= 0 => "—",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        < 1024 * 1024 * 1024 => $"{bytes / (1024.0 * 1024):0.#} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):0.##} GB"
    };

    /// <summary>Abre directamente un capítulo desde la lista de capítulos de la ficha.</summary>
    public void OpenChapter(Book chapter)
    {
        if (chapter != null) RaiseRequestOpenReader(chapter);
    }

    /// <summary>
    /// Asigna la categoría seleccionada al manga actual y a todos los capítulos que integran la serie.
    /// </summary>
    public override async Task SetCategoryAsync(string? categoryId)
    {
        await base.SetCategoryAsync(categoryId);
        if (Chapters.Count > 1)
        {
            foreach (var ch in Chapters)
            {
                if (ch.CategoryId != categoryId)
                {
                    ch.CategoryId = categoryId;
                    await AppServices.BookRepository.UpdateAsync(ch);
                }
            }
        }
    }
}
