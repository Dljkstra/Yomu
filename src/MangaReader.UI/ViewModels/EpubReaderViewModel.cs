using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MangaReader.Domain.Common;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using MangaReader.UI.Services;

namespace MangaReader.UI.ViewModels;

public partial class EpubReaderViewModel : ObservableObject
{
    private readonly IBookRepository _bookRepository;
    private readonly ISettingsRepository _settingsRepository;
    private readonly IAnnotationRepository _annotationRepository;
    private IEpubReaderEngine? _engine;
    private Book? _currentBook;
    private DateTime _sessionStartUtc;
    private int _sessionStartChapter;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string _author = string.Empty;

    [ObservableProperty]
    private int _currentChapterIndex = 0;

    [ObservableProperty]
    private int _totalChapters = 1;

    [ObservableProperty]
    private string _currentChapterTitle = string.Empty;

    [ObservableProperty]
    private string _currentHtml = string.Empty;

    [ObservableProperty]
    private EpubTheme _theme = EpubTheme.Light;

    [ObservableProperty]
    private double _fontSize = 18.0;

    [ObservableProperty]
    private string _fontFamily = "Segoe UI";

    [ObservableProperty]
    private double _lineHeight = 1.6;

    [ObservableProperty]
    private double _marginWidth = 48.0;

    [ObservableProperty]
    private bool _isTocOpen = false;

    [ObservableProperty]
    private bool _isSettingsOpen = false;

    public ObservableCollection<EpubTocItem> TableOfContents { get; } = new();
    public ObservableCollection<EpubSpineItem> Spine { get; } = new();

    public event Action? OnCloseRequested;
    public event Action<string>? OnHtmlReady;

    /// <summary>Anotaciones (resaltados, notas y citas) del libro actual.</summary>
    public ObservableCollection<Annotation> Annotations { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSelectionBarVisible))]
    private bool _hasSelection;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSelectionBarVisible))]
    private bool _isNoteEditorOpen;

    /// <summary>La barra flotante de seleccion debe permanecer visible mientras hay
    /// seleccion activa o mientras el editor de nota esta abierto (asi el flyout no
    /// se queda hueso si llega un evento de seleccion vacia mientras se escribe).</summary>
    public bool IsSelectionBarVisible => HasSelection || IsNoteEditorOpen;

    [ObservableProperty]
    private string _selectionText = string.Empty;

    private string? _selectionLocatorJson;

    [ObservableProperty]
    private bool _isAnnotationsPanelOpen;

    /// <summary>La vista debe re-aplicar los resaltados del capitulo actual.</summary>
    public event Action? AnnotationsChanged;

    /// <summary>La vista debe hacer scroll hasta la anotacion con ese id (tras re-aplicar).</summary>
    public event Action<string>? RequestScrollToAnnotation;

    public EpubReaderViewModel()
    {
        _bookRepository = AppServices.BookRepository;
        _settingsRepository = AppServices.SettingsRepository;
        _annotationRepository = AppServices.AnnotationRepository;
    }

    public async Task OpenBookAsync(Book book)
    {
        DismissSelection();
        _currentBook = book;
        Title = book.Title;
        Author = book.Author ?? string.Empty;

        var settings = await _settingsRepository.GetSettingsAsync();
        Theme = settings.EpubDefaultTheme;
        FontSize = settings.EpubFontSize;
        FontFamily = settings.EpubFontFamily;
        LineHeight = settings.EpubLineHeight;
        MarginWidth = settings.EpubMarginWidth;

        _engine?.Dispose();
        _engine = AppServices.CreateEpubEngine();

        bool loaded = await _engine.LoadAsync(book.FilePath);
        if (!loaded) return;

        Spine.Clear();
        foreach (var item in _engine.Spine)
        {
            Spine.Add(item);
        }

        TableOfContents.Clear();
        foreach (var item in _engine.TableOfContents)
        {
            TableOfContents.Add(item);
        }

        TotalChapters = Math.Max(1, Spine.Count);

        // Restaurar capítulo a partir de CurrentPage o CurrentChapterId
        int targetChapter = Math.Clamp(book.CurrentPage - 1, 0, TotalChapters - 1);
        CurrentChapterIndex = targetChapter;
        SavedScrollRatio = book.ScrollOffset;
        _sessionStartUtc = DateTime.UtcNow;
        _sessionStartChapter = CurrentChapterIndex;

        await LoadAnnotationsAsync();
        await RenderChapterAsync();
    }

    [ObservableProperty]
    private double _savedScrollRatio = 0.0;

    private CancellationTokenSource? _saveDebounceCts;

    public void UpdateScrollPosition(double ratio)
    {
        SavedScrollRatio = ratio;
        if (_currentBook != null)
        {
            _currentBook.ScrollOffset = ratio;
            ScheduleProgressSave();
        }
    }

    private void ScheduleProgressSave()
    {
        _saveDebounceCts?.Cancel();
        _saveDebounceCts?.Dispose();
        _saveDebounceCts = new CancellationTokenSource();
        var token = _saveDebounceCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(2000, token);
                if (!token.IsCancellationRequested)
                {
                    await SaveProgressAsync();
                }
            }
            catch (OperationCanceledException) { }
        }, token);
    }

    [RelayCommand]
    public async Task NextChapterAsync()
    {
        if (CurrentChapterIndex < TotalChapters - 1)
        {
            SavedScrollRatio = 0.0;
            if (_currentBook != null) _currentBook.ScrollOffset = 0.0;
            CurrentChapterIndex++;
            await RenderChapterAsync();
            await SaveProgressAsync();
        }
    }

    [RelayCommand]
    public async Task PreviousChapterAsync()
    {
        if (CurrentChapterIndex > 0)
        {
            SavedScrollRatio = 0.0;
            if (_currentBook != null) _currentBook.ScrollOffset = 0.0;
            CurrentChapterIndex--;
            await RenderChapterAsync();
            await SaveProgressAsync();
        }
    }

    [RelayCommand]
    public async Task GoToChapterAsync(EpubSpineItem? item)
    {
        if (item == null) return;
        int index = Spine.IndexOf(item);
        if (index >= 0)
        {
            SavedScrollRatio = 0.0;
            if (_currentBook != null) _currentBook.ScrollOffset = 0.0;
            CurrentChapterIndex = index;
            IsTocOpen = false;
            await RenderChapterAsync();
            await SaveProgressAsync();
        }
    }

    public async Task<bool> GoToChapterByHrefAsync(string? href)
    {
        if (string.IsNullOrWhiteSpace(href) || Spine.Count == 0) return false;
        string cleanHref = href.Split('#', '?')[0].Trim();
        if (string.IsNullOrWhiteSpace(cleanHref)) return false;

        string targetName = Path.GetFileName(cleanHref);
        var match = Spine.FirstOrDefault(s =>
            string.Equals(s.FilePath, cleanHref, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(s.Id, cleanHref, StringComparison.OrdinalIgnoreCase) ||
            (!string.IsNullOrEmpty(targetName) &&
             string.Equals(Path.GetFileName(s.FilePath), targetName, StringComparison.OrdinalIgnoreCase)));

        if (match == null) return false;
        await GoToChapterAsync(match);
        return true;
    }

    [RelayCommand]
    public async Task SetThemeAsync(int themeIndex)
    {
        Theme = (EpubTheme)themeIndex;
        await RenderChapterAsync();

        var settings = await _settingsRepository.GetSettingsAsync();
        settings.EpubDefaultTheme = Theme;
        await _settingsRepository.SaveSettingsAsync(settings);
    }

    [RelayCommand]
    public async Task ChangeFontSizeAsync(double delta)
    {
        FontSize = Math.Clamp(FontSize + delta, 12.0, 36.0);
        await RenderChapterAsync();

        var settings = await _settingsRepository.GetSettingsAsync();
        settings.EpubFontSize = FontSize;
        await _settingsRepository.SaveSettingsAsync(settings);
    }

    [RelayCommand]
    public void ToggleToc()
    {
        IsTocOpen = !IsTocOpen;
        if (IsTocOpen) IsSettingsOpen = false;
    }

    [RelayCommand]
    public void ToggleSettings()
    {
        IsSettingsOpen = !IsSettingsOpen;
        if (IsSettingsOpen) IsTocOpen = false;
    }

    [RelayCommand]
    public async Task CloseAsync()
    {
        DismissSelection();
        await FlushOnAppExitAsync();

        _engine?.Dispose();
        _engine = null;
        Spine.Clear();
        TableOfContents.Clear();
        Annotations.Clear();
        CurrentHtml = string.Empty;
        OnCloseRequested?.Invoke();
    }

    public async Task FlushOnAppExitAsync()
    {
        _saveDebounceCts?.Cancel();
        _saveDebounceCts?.Dispose();
        _saveDebounceCts = null;

        if (_currentBook == null) return;

        try { await SaveProgressAsync(); } catch { }
        try
        {
            int seconds = (int)(DateTime.UtcNow - _sessionStartUtc).TotalSeconds;
            int chaptersDelta = Math.Max(0, CurrentChapterIndex - _sessionStartChapter);
            if (seconds >= 5)
            {
                await AppServices.ReadingStatsRepository.RecordSessionAsync(_currentBook.Id, seconds, chaptersDelta);
            }
        }
        catch { }

        _currentBook = null;
    }

    private async Task RenderChapterAsync()
    {
        if (_engine == null || Spine.Count == 0) return;

        DismissSelection();
        var currentSpineItem = Spine[CurrentChapterIndex];
        CurrentChapterTitle = currentSpineItem.Title;

        CurrentHtml = await _engine.RenderChapterHtmlAsync(
            currentSpineItem.Id,
            Theme,
            FontSize,
            FontFamily,
            LineHeight,
            MarginWidth);

        OnHtmlReady?.Invoke(CurrentHtml);
    }

    private async Task SaveProgressAsync()
    {
        if (_currentBook == null || TotalChapters <= 0) return;

        double progress = ((double)(CurrentChapterIndex + 1) / TotalChapters) * 100.0;
        _currentBook.CurrentPage = CurrentChapterIndex + 1;
        _currentBook.TotalPages = TotalChapters;
        _currentBook.ReadingPosition = progress;
        _currentBook.CurrentChapterId = Spine.Count > CurrentChapterIndex ? Spine[CurrentChapterIndex].Id : null;

        await _bookRepository.UpdateProgressAsync(_currentBook.Id, _currentBook.CurrentPage, _currentBook.TotalPages, progress, _currentBook.CurrentChapterId, _currentBook.ScrollOffset);
    }

    // ------- Anotaciones: resaltados, notas y citas -------

    private string CurrentChapterId =>
        Spine.Count > 0 && CurrentChapterIndex < Spine.Count ? Spine[CurrentChapterIndex].Id : string.Empty;

    /// <summary>Id del capítulo que se está mostrando (para que la vista filtre los resaltados).</summary>
    public string ActiveChapterId => CurrentChapterId;

    /// <summary>Marcadores del capítulo actual listos para enviar al JS: resaltados de
    /// color y notas (una nota ancla visualmente su texto en la página, no solo en el panel).
    /// Las citas puras (sin color ni nota) se listan en el panel pero no pintan en el texto.</summary>
    public List<Annotation> ChapterMarkers =>
        Annotations.Where(a => a.ChapterId == CurrentChapterId
            && (a.IsHighlight || !string.IsNullOrWhiteSpace(a.Note))).ToList();

    public void HandleSelectionMessage(bool empty, string? text, string? locatorJson)
    {
        if (empty || string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(locatorJson))
        {
            HasSelection = false;
            // Si el editor de nota esta abierto conservamos el texto y el localizador
            // capturados para poder guardar la nota aunque la WebView dispare un evento
            // de seleccion vacia mientras el usuario escribe en el flyout.
            if (!IsNoteEditorOpen)
            {
                SelectionText = string.Empty;
                _selectionLocatorJson = null;
            }
            return;
        }
        SelectionText = text;
        _selectionLocatorJson = locatorJson;
        HasSelection = true;
    }

    public async Task LoadAnnotationsAsync()
    {
        Annotations.Clear();
        if (_currentBook == null) return;
        var list = await _annotationRepository.GetForBookAsync(_currentBook.Id);
        foreach (var a in list) Annotations.Add(a);
    }

    private Annotation? CreateFromSelection(string? colorKey, string? note)
    {
        if (_currentBook == null || string.IsNullOrWhiteSpace(_selectionLocatorJson)) return null;
        return new Annotation
        {
            BookId = _currentBook.Id,
            ChapterId = CurrentChapterId,
            ChapterTitle = CurrentChapterTitle,
            Text = SelectionText,
            ColorKey = colorKey,
            Note = note,
            Locator = _selectionLocatorJson
        };
    }

    public async Task AddHighlightAsync(string colorKey)
    {
        var a = CreateFromSelection(colorKey, note: null);
        if (a == null) return;
        await _annotationRepository.AddAsync(a);
        Annotations.Add(a);
        ClearSelection();
        AnnotationsChanged?.Invoke();
    }

    public async Task AddNoteAsync(string note)
    {
        if (string.IsNullOrWhiteSpace(note)) return;
        var a = CreateFromSelection(colorKey: null, note: note.Trim());
        if (a == null) return;
        await _annotationRepository.AddAsync(a);
        Annotations.Add(a);
        ClearSelection();
        AnnotationsChanged?.Invoke();
    }

    public async Task SaveCitationAsync()
    {
        var a = CreateFromSelection(colorKey: null, note: null);
        if (a == null) return;
        await _annotationRepository.AddAsync(a);
        Annotations.Add(a);
        ClearSelection();
        AnnotationsChanged?.Invoke();
    }

    public async Task DeleteAnnotationAsync(string id)
    {
        var a = Annotations.FirstOrDefault(x => x.Id == id);
        if (a == null) return;
        await _annotationRepository.DeleteAsync(id);
        Annotations.Remove(a);
        AnnotationsChanged?.Invoke();
    }

    public async Task JumpToAnnotationAsync(string id)
    {
        var a = Annotations.FirstOrDefault(x => x.Id == id);
        if (a == null) return;

        int idx = -1;
        for (int i = 0; i < Spine.Count; i++)
        {
            if (Spine[i].Id == a.ChapterId) { idx = i; break; }
        }

        if (idx >= 0 && idx != CurrentChapterIndex)
        {
            CurrentChapterIndex = idx;
            await RenderChapterAsync();
            await SaveProgressAsync();
        }

        RequestScrollToAnnotation?.Invoke(id);
    }

    public void ToggleAnnotationsPanel() => IsAnnotationsPanelOpen = !IsAnnotationsPanelOpen;

    /// <summary>Descarte explicito de la seleccion actual (boton X de la barra).</summary>
    public void DismissSelection()
    {
        IsNoteEditorOpen = false;
        ClearSelection();
    }

    /// <summary>El flyout de nota se ha cerrado: limpiamos la seleccion pendiente si ya
    /// no hay una seleccion activa en la WebView.</summary>
    public void OnNoteEditorClosed()
    {
        IsNoteEditorOpen = false;
        if (!HasSelection)
        {
            SelectionText = string.Empty;
            _selectionLocatorJson = null;
        }
    }

    private void ClearSelection()
    {
        HasSelection = false;
        SelectionText = string.Empty;
        _selectionLocatorJson = null;
    }

    /// <summary>Texto de una cita para copiar al portapapeles.</summary>
    public string FormatCitation(Annotation a) => AnnotationFormatter.FormatCitation(a, Title);

    /// <summary>Todas las anotaciones del libro agrupadas por capítulo en Markdown.</summary>
    public string BuildMarkdownExport() => AnnotationFormatter.BuildMarkdown(Title, Author, Annotations);
}
