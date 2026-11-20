using CommunityToolkit.Mvvm.ComponentModel;

namespace MangaReader.Domain.Models;

public partial class Book : ObservableObject
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string FilePath { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public DateTime DateAdded { get; set; } = DateTime.UtcNow;
    public DateTime? LastRead { get; set; }
    
    [ObservableProperty]
    private FormatType _format = FormatType.Unknown;

    [ObservableProperty]
    private ContentType _contentType = ContentType.Manga;
    
    // Metadatos
    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string? _author;

    [ObservableProperty]
    private string? _artist;

    [ObservableProperty]
    private string? _series;

    public int? Volume { get; set; }
    public double? Chapter { get; set; }
    public string? Language { get; set; }
    public string? Publisher { get; set; }
    public string? Genre { get; set; }

    private string? _description;
    public string? Description
    {
        get => _description;
        set => SetProperty(ref _description, MangaReader.Domain.Common.SynopsisSanitizer.Clean(value));
    }

    [ObservableProperty]
    private string? _coverPath;

    public string? Tags { get; set; }

    // Progreso
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageProgressText))]
    [NotifyPropertyChangedFor(nameof(IsCompleted))]
    private int _currentPage = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageProgressText))]
    [NotifyPropertyChangedFor(nameof(IsCompleted))]
    private int _totalPages = 1;

    public string? CurrentChapterId { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormattedProgress))]
    [NotifyPropertyChangedFor(nameof(PageProgressText))]
    [NotifyPropertyChangedFor(nameof(IsCompleted))]
    private double _readingPosition = 0.0; // 0 a 100%

    /// <summary>
    /// Desplazamiento exacto de scroll vertical donde se quedó el usuario (ratio 0.0-1.0 en EPUB, píxeles en PDF/Manga).
    /// </summary>
    [ObservableProperty]
    private double _scrollOffset = 0.0;

    // Un total de páginas <=1 casi siempre significa "aún no medido" (p. ej. PDF/CBR
    // antes de abrirlos), nunca "leído por completo": por eso exigimos TotalPages > 1
    // para considerar completado por páginas y evitamos marcar mangas en progreso como terminados.
    public bool IsCompleted => ReadingPosition >= 99.0 || (TotalPages > 1 && CurrentPage >= TotalPages);
    public string FormattedProgress => $"{Math.Round(ReadingPosition, 0)}%";
    public static Func<int, int, string, string>? PageProgressFormatter { get; set; }
    public static Func<string, string>? Localizer { get; set; }
    public string LngResumeButton => Localizer != null ? Localizer("Home_ResumeButton") : "Resume";
    public string LngResumeReading => Localizer != null ? Localizer("Home_ResumeReading") : "RESUME READING";
    public string LngChapters => Localizer != null ? Localizer("Home_Chapters") : "Chapters";
    public string LngContinueBadge => Localizer != null ? Localizer("Home_ContinueBadge") : "CONTINUE";
    public string PageProgressText => TotalPages > 1
        ? (PageProgressFormatter != null ? PageProgressFormatter(CurrentPage, TotalPages, FormattedProgress) : $"Pág. {CurrentPage} de {TotalPages} ({FormattedProgress})")
        : FormattedProgress;

    // Estados
    [ObservableProperty]
    private bool _isFavorite = false;

    [ObservableProperty]
    private bool _isHidden = false;

    [ObservableProperty]
    private bool _isMissing = false;

    public string? CategoryId { get; set; }

    // Preferencias específicas por libro / manga
    [ObservableProperty]
    private ReadingDirection _readingDirection = ReadingDirection.RightToLeft;

    [ObservableProperty]
    private ReaderViewMode _viewMode = ReaderViewMode.SinglePage;

    // Deduplicación e integridad
    public string? QuickHash { get; set; }
}
