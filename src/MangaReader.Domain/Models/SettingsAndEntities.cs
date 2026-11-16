using CommunityToolkit.Mvvm.ComponentModel;

namespace MangaReader.Domain.Models;

public partial class Category : ObservableObject
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    
    [ObservableProperty]
    private string _name = string.Empty;

    public ContentType TargetType { get; set; } = ContentType.Manga;
    public int DisplayOrder { get; set; } = 0;

    [ObservableProperty]
    private string? _coverPath;
}

public partial class WatchedFolder : ObservableObject
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Path { get; set; } = string.Empty;

    [ObservableProperty]
    private bool _isPaused = false;

    public bool Recursive { get; set; } = true;

    [ObservableProperty]
    private DateTime? _lastScanned;
}

public partial class ExcludedPattern : ObservableObject
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Pattern { get; set; } = string.Empty;
    public ExclusionType Type { get; set; } = ExclusionType.Folder;
}

public class AppSettings
{
    public AppThemeMode Theme { get; set; } = AppThemeMode.System;
    public AppLanguage Language { get; set; } = AppLanguage.System;
    public EpubTheme EpubDefaultTheme { get; set; } = EpubTheme.Light;
    public ReadingDirection MangaDefaultDirection { get; set; } = ReadingDirection.RightToLeft;
    public ReaderViewMode MangaDefaultViewMode { get; set; } = ReaderViewMode.SinglePage;
    public PdfBehavior PdfDefaultBehavior { get; set; } = PdfBehavior.Ask;
    public bool SplitDoublePages { get; set; } = false;
    public bool InvertHorizontal { get; set; } = false;
    public int MaxConcurrentCoverTasks { get; set; } = 4;
    public double EpubFontSize { get; set; } = 18.0;
    public string EpubFontFamily { get; set; } = "Segoe UI";
    public double EpubLineHeight { get; set; } = 1.6;
    public double EpubMarginWidth { get; set; } = 48.0;
}
