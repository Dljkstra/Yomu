using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using MangaReader.Domain.Models;
using MangaReader.UI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace MangaReader.UI.Views;

/// <summary>
/// Prototipo de importación desde carpetas públicas de Google Drive.
/// Navegación por subcarpetas + descarga individual accionada por el usuario
/// (cada descarga se importa a la biblioteca reutilizando el pipeline existente).
/// </summary>
public sealed partial class GoogleDriveImportView : UserControl
{
    private readonly ObservableCollection<DriveRowVm> _rows = new();
    // Ruta navegada: el primer elemento es siempre la raíz analizada.
    private readonly List<(string Id, string Name)> _trail = new();

    // Cancela la lectura de carpeta en curso al navegar: evita respuestas fuera de orden.
    private CancellationTokenSource? _navCts;

    /// <summary>Se dispara tras importar un archivo para que la shell refresque las bibliotecas.</summary>
    public event Action? OnLibraryChanged;

    public GoogleDriveImportView()
    {
        InitializeComponent();
        ItemsList.ItemsSource = _rows;
        Loaded += (s, e) => ApplyLocalization();
        AppServices.Loc.LanguageChanged += () => DispatcherQueue.TryEnqueue(ApplyLocalization);
    }

    private void ApplyLocalization()
    {
        var loc = AppServices.Loc;
        if (DriveTitleText != null) DriveTitleText.Text = loc["Drive_Title"];
        if (DriveDescText != null) DriveDescText.Text = loc["Drive_Desc"];
        if (AnalyzeButtonText != null) AnalyzeButtonText.Text = loc["Drive_Analyze"];
        if (DriveDestLabel != null) DriveDestLabel.Text = loc["Drive_DestHeader"];
        if (DriveDestItemAsk != null) DriveDestItemAsk.Content = loc["Drive_DestAsk"];
        if (DriveDestItemBooks != null) DriveDestItemBooks.Content = loc["Drive_DestBooks"];
        if (DriveDestItemManga != null) DriveDestItemManga.Content = loc["Drive_DestManga"];
    }

    private async void OnAnalyzeClick(object sender, RoutedEventArgs e)
    {
        var loc = AppServices.Loc;
        string input = LinkBox.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(input))
        {
            ShowStatus(loc["Drive_EmptyUrl"]);
            return;
        }

        if (AppServices.GoogleDrive.TryExtractFileId(input, out var fileId))
        {
            _trail.Clear();
            await LoadSingleFileAsync(fileId);
            return;
        }

        if (!AppServices.GoogleDrive.TryExtractFolderId(input, out var folderId))
        {
            ShowStatus(loc["Drive_InvalidUrl"]);
            return;
        }

        _trail.Clear();
        _trail.Add((folderId, loc["Drive_Root"]));
        await LoadCurrentFolderAsync();
    }

    private async Task LoadSingleFileAsync(string fileId)
    {
        _navCts?.Cancel();
        var cts = new CancellationTokenSource();
        _navCts = cts;
        var token = cts.Token;

        SetBusy(true);
        ClearStatus();
        try
        {
            var node = await AppServices.GoogleDrive.GetSingleFileAsync(fileId, token);
            _rows.Clear();
            BreadcrumbBar.Visibility = Visibility.Collapsed;

            if (node != null)
            {
                _rows.Add(new DriveRowVm(node));
            }
            else
            {
                ShowStatus("No se pudo acceder al archivo o no es público.");
            }
        }
        catch (OperationCanceledException)
        {
            // navegación rápida: ignorar
        }
        catch (Exception ex)
        {
            ShowStatus("Error al leer el archivo: " + ex.Message);
        }
        finally
        {
            if (_navCts == cts) SetBusy(false);
        }
    }

    private async void OnOpenFolderClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: DriveRowVm { IsFolder: true } vm })
        {
            _trail.Add((vm.Node.Id, vm.Node.Name));
            await LoadCurrentFolderAsync();
        }
    }

    private async void OnUpClick(object sender, RoutedEventArgs e)
    {
        if (_trail.Count > 1)
        {
            _trail.RemoveAt(_trail.Count - 1);
            await LoadCurrentFolderAsync();
        }
    }

    private async Task LoadCurrentFolderAsync()
    {
        if (_trail.Count == 0) return;
        var (id, _) = _trail[^1];

        // Cancela la lectura previa: si el usuario navega rápido, una respuesta lenta
        // y desfasada no debe sobrescribir la lista de la carpeta actual.
        _navCts?.Cancel();
        var cts = new CancellationTokenSource();
        _navCts = cts;
        var token = cts.Token;

        SetBusy(true);
        ClearStatus();
        try
        {
            var nodes = await AppServices.GoogleDrive.ListFolderAsync(id, token);

            _rows.Clear();
            // Carpetas primero, luego archivos; dentro, orden natural por título.
            foreach (var n in nodes
                        .OrderBy(n => n.IsFolder ? 0 : 1)
                        .ThenBy(n => n.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                _rows.Add(new DriveRowVm(n));
            }

            UpdateBreadcrumb();
            BreadcrumbBar.Visibility = Visibility.Visible;

            if (_rows.Count == 0)
                ShowStatus("Esta carpeta está vacía o no contiene elementos accesibles.");
        }
        catch (OperationCanceledException)
        {
            // navegación rápida: ignorar
        }
        catch (Exception ex)
        {
            ShowStatus("Error al leer la carpeta: " + ex.Message);
        }
        finally
        {
            // Solo la navegación vigente apaga su spinner; una cancelada no interfiere.
            if (_navCts == cts) SetBusy(false);
        }
    }

    private async void OnDownloadClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DriveRowVm vm }) return;
        if (!vm.Node.IsSupportedDocument || vm.IsBusy || vm.IsImported) return;

        var loc = AppServices.Loc;
        ContentType? targetType = null;
        string? destTag = (DriveDestCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString();

        if (destTag == "Book")
        {
            targetType = ContentType.Book;
        }
        else if (destTag == "Manga")
        {
            targetType = ContentType.Manga;
        }
        else
        {
            // Modo "Preguntar": consultar al usuario mediante ContentDialog
            var dialog = new ContentDialog
            {
                Title = loc["Drive_DialogTitle"],
                Content = new TextBlock
                {
                    Text = loc.Get("Drive_DialogPrompt", vm.DisplayName),
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 14
                },
                PrimaryButtonText = loc["Drive_BtnBooks"],
                SecondaryButtonText = loc["Drive_BtnManga"],
                CloseButtonText = loc["Detail_CancelBtn"],
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = this.XamlRoot
            };

            var res = await dialog.ShowAsync();
            if (res == ContentDialogResult.Primary)
            {
                targetType = ContentType.Book;
            }
            else if (res == ContentDialogResult.Secondary)
            {
                targetType = ContentType.Manga;
            }
            else
            {
                return;
            }
        }

        vm.IsBusy = true;
        vm.StatusText = loc["Drive_Downloading"];

        try
        {
            string folderName = _trail.Count > 0 ? _trail[^1].Name : "Drive";
            string dest = Path.Combine(DataPaths.GoogleDriveImportsPath, Sanitize(folderName));

            var progress = new Progress<double>(p =>
                vm.StatusText = $"{loc["Drive_Downloading"]} {p * 100:0}%");

            string localPath = await AppServices.GoogleDrive.DownloadFileAsync(vm.Node, dest, progress);

            vm.StatusText = loc.IsSpanish ? "Generando portada…" : "Generating cover…";
            Book book = await ImportLocalFileAsync(localPath, targetType);

            vm.ImportedCoverPath = book.CoverPath;
            vm.IsImported = true;
            string destName = book.ContentType == ContentType.Book ? (loc.IsSpanish ? "Libros" : "Books") : "Manga";
            vm.StatusText = string.IsNullOrWhiteSpace(book.Title)
                ? $"{loc["Drive_Imported"]} ({destName})"
                : $"{loc["Drive_Imported"]} ({destName}) · {book.Title}";

            OnLibraryChanged?.Invoke();
        }
        catch (OperationCanceledException)
        {
            vm.StatusText = "Descarga cancelada";
            vm.IsBusy = false;
        }
        catch (Exception ex)
        {
            vm.StatusText = "Error: " + ex.Message;
        }
        finally
        {
            vm.IsBusy = false;
        }
    }

    /// <summary>
    /// Registra el archivo descargado usando el mismo pipeline que el escáner / apertura manual:
    /// detección, metadatos, portada interna y, si no la hay, búsqueda en línea.
    /// </summary>
    private static async Task<Book> ImportLocalFileAsync(string path, ContentType? targetType = null)
    {
        var existing = await AppServices.BookRepository.GetByPathAsync(path);
        if (existing != null)
        {
            if (targetType.HasValue && existing.ContentType != targetType.Value)
            {
                existing.ContentType = targetType.Value;
                await AppServices.BookRepository.UpdateAsync(existing);
            }
            return existing;
        }

        // Dedup por contenido: si el mismo archivo ya está en la biblioteca (otra ruta
        // o carpeta), no se duplica al volver a descargarlo.
        string quickHash = AppServices.DetectionService.ComputeQuickHash(path);
        var byHash = await AppServices.BookRepository.GetByQuickHashAsync(quickHash);
        if (byHash != null)
        {
            if (targetType.HasValue && byHash.ContentType != targetType.Value)
            {
                byHash.ContentType = targetType.Value;
                await AppServices.BookRepository.UpdateAsync(byHash);
            }
            return byHash;
        }

        var detection = await AppServices.DetectionService.DetectFileAsync(path);
        var info = new FileInfo(path);

        var book = new Book
        {
            FilePath = path,
            FileName = info.Name,
            FileSize = info.Length,
            DateAdded = DateTime.UtcNow,
            Format = detection.Format,
            ContentType = targetType ?? detection.SuggestedContentType,
            Title = Path.GetFileNameWithoutExtension(info.Name),
            QuickHash = quickHash
        };

        try { await AppServices.ScannerService.PopulateMetadataAsync(book); }
        catch { /* metadatos no críticos */ }

        try { book.CoverPath = await AppServices.CoverService.GetOrCreateCoverAsync(book); }
        catch { /* portada no crítica */ }

        await AppServices.BookRepository.AddAsync(book);

        if (string.IsNullOrEmpty(book.CoverPath))
        {
            try { await AppServices.OnlineCoverSearch.SearchCoverAsync(book); }
            catch { /* sin portada en línea */ }
        }

        return book;
    }

    private void UpdateBreadcrumb()
    {
        BreadcrumbText.Text = string.Join("  ›  ", _trail.Select(t => t.Name));
        UpButton.IsEnabled = _trail.Count > 1;
    }

    private void SetBusy(bool busy)
    {
        LoadRing.IsActive = busy;
        LoadRing.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        AnalyzeButton.IsEnabled = !busy;
    }

    private void ShowStatus(string msg)
    {
        StatusText.Text = msg;
        StatusText.Visibility = Visibility.Visible;
    }

    private void ClearStatus() => StatusText.Visibility = Visibility.Collapsed;

    private static string Sanitize(string name)
    {
        if (name == "Raíz") return "Drive";
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name.Trim();
    }
}

/// <summary>Fila de la lista: envuelve un <see cref="DriveNode"/> con estado de descarga.</summary>
public sealed partial class DriveRowVm : ObservableObject
{
    public DriveNode Node { get; }
    public string DisplayName { get; }
    public bool IsFolder => Node.IsFolder;

    [ObservableProperty] private string _statusText;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isImported;
    [ObservableProperty] private string? _importedCoverPath;

    public DriveRowVm(DriveNode node)
    {
        Node = node;
        DisplayName = node.Name;
        _statusText = BuildSubtitle(node);
    }

    /// <summary>Inicial para el mosaico de portada ausente.</summary>
    public string FirstLetter =>
        string.IsNullOrWhiteSpace(DisplayName) ? "?" : char.ToUpperInvariant(DisplayName[0]).ToString();

    public string? PreviewImageSource
    {
        get
        {
            if (Node.IsFolder) return null;
            if (!string.IsNullOrEmpty(ImportedCoverPath)) return ImportedCoverPath;
            // Google solo sirve miniaturas de imágenes; para epub/pdf no aplica.
            if (Node.MimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                return AppServices.GoogleDrive.GetThumbnailUrl(Node.Id, 400);
            return null;
        }
    }

    public bool ShowBusy => IsBusy;
    public bool ShowDownloadButton => Node.IsSupportedDocument && !IsBusy && !IsImported && !IsFolder;
    public bool ShowImportedBadge => IsImported;
    public bool ShowUnsupportedBadge => !Node.IsFolder && !Node.IsSupportedDocument;

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowBusy));
        OnPropertyChanged(nameof(ShowDownloadButton));
    }

    partial void OnIsImportedChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowImportedBadge));
        OnPropertyChanged(nameof(ShowDownloadButton));
    }

    public string DownloadText => AppServices.Loc.IsSpanish ? "Descargar" : "Download";
    public string AddedText => AppServices.Loc.IsSpanish ? "✓ Añadido a la biblioteca" : "✓ Added to library";
    public string UnsupportedText => AppServices.Loc.IsSpanish ? "No importable" : "Unsupported";

    partial void OnImportedCoverPathChanged(string? value) =>
        OnPropertyChanged(nameof(PreviewImageSource));

    private static string BuildSubtitle(DriveNode n)
    {
        bool isEs = AppServices.Loc.IsSpanish;
        string folderWord = isEs ? "Carpeta" : "Folder";
        if (n.IsFolder)
            return string.IsNullOrEmpty(n.LastModified) ? folderWord : $"{folderWord} · {n.LastModified}";

        string kind = string.IsNullOrEmpty(n.Extension) ? n.MimeType : n.Extension.TrimStart('.').ToUpperInvariant();
        if (!n.IsSupportedDocument)
            return isEs ? $"No importable · {kind}" : $"Unsupported · {kind}";
        return string.IsNullOrEmpty(n.LastModified) ? kind : $"{kind} · {n.LastModified}";
    }
}
