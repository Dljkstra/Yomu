using System.Collections.ObjectModel;
using System.IO.Compression;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using MangaReader.UI.Services;

namespace MangaReader.UI.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsRepository _settingsRepository;
    private readonly IFolderScannerService _scannerService;
    private readonly IBookRepository _bookRepository;
    private readonly ThemeService _themeService;

    [ObservableProperty]
    private int _selectedThemeIndex = 0; // 0 = Sistema, 1 = Claro, 2 = Oscuro

    [ObservableProperty]
    private int _selectedLanguageIndex = 0; // 0 = Sistema, 1 = Español, 2 = English

    [ObservableProperty]
    private bool _isScanning = false;

    [ObservableProperty]
    private string _scanStatusText = string.Empty;

    [ObservableProperty]
    private int _scanProgress = 0;

    [ObservableProperty]
    private string _newExclusionPattern = string.Empty;

    [ObservableProperty]
    private int _newExclusionType = 0; // 0 = Folder, 1 = File, 2 = Extension

    [ObservableProperty]
    private bool _hasWatchedFolders = false;

    [ObservableProperty]
    private bool _hasExcludedPatterns = false;

    [ObservableProperty]
    private bool _hasHiddenBooks = false;

    [ObservableProperty]
    private bool _isOptimizing = false;

    [ObservableProperty]
    private string _optimizationStatus = string.Empty;

    [ObservableProperty]
    private bool _isCheckingUpdates = false;

    [ObservableProperty]
    private string _updateStatusText = string.Empty;

    [ObservableProperty]
    private string? _updateUrl = null;

    public ObservableCollection<WatchedFolder> WatchedFolders { get; } = new();
    public ObservableCollection<ExcludedPattern> ExcludedPatterns { get; } = new();
    public ObservableCollection<Book> HiddenBooks { get; } = new();

    private CancellationTokenSource? _scanCts;

    public SettingsViewModel()
    {
        _settingsRepository = AppServices.SettingsRepository;
        _scannerService = AppServices.ScannerService;
        _bookRepository = AppServices.BookRepository;
        _themeService = AppServices.ThemeService;
    }

    [RelayCommand]
    public async Task InitializeAsync()
    {
        var settings = await _settingsRepository.GetSettingsAsync();
        SelectedThemeIndex = (int)settings.Theme;
        SelectedLanguageIndex = (int)settings.Language;

        await LoadWatchedFoldersAsync();
        await LoadExcludedPatternsAsync();
        await LoadHiddenBooksAsync();
    }

    public async Task SetLanguageAsync(int index)
    {
        SelectedLanguageIndex = index;
        var lang = (AppLanguage)index;
        var settings = await _settingsRepository.GetSettingsAsync();
        settings.Language = lang;
        await _settingsRepository.SaveSettingsAsync(settings);
        AppServices.Loc.SetLanguage(lang);
    }

    public async Task LoadWatchedFoldersAsync()
    {
        var folders = await _settingsRepository.GetWatchedFoldersAsync();
        WatchedFolders.Clear();
        foreach (var f in folders)
        {
            WatchedFolders.Add(f);
        }
        HasWatchedFolders = WatchedFolders.Count > 0;
    }

    public async Task LoadExcludedPatternsAsync()
    {
        var list = await _settingsRepository.GetExcludedPatternsAsync();
        ExcludedPatterns.Clear();
        foreach (var p in list)
        {
            ExcludedPatterns.Add(p);
        }
        HasExcludedPatterns = ExcludedPatterns.Count > 0;
    }

    public async Task LoadHiddenBooksAsync()
    {
        var books = await _bookRepository.GetAllAsync(includeHidden: true);
        HiddenBooks.Clear();
        foreach (var b in books.Where(b => b.IsHidden))
        {
            HiddenBooks.Add(b);
        }
        HasHiddenBooks = HiddenBooks.Count > 0;
    }

    [RelayCommand]
    public async Task ChangeThemeAsync(int themeIndex)
    {
        if (themeIndex < 0 || themeIndex > 2) return;
        SelectedThemeIndex = themeIndex;
        var themeMode = (AppThemeMode)themeIndex;

        var settings = await _settingsRepository.GetSettingsAsync();
        settings.Theme = themeMode;
        await _settingsRepository.SaveSettingsAsync(settings);

        _themeService.ApplyTheme(themeMode);
    }

    [RelayCommand]
    public async Task AddWatchedFolderAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;

        var folder = new WatchedFolder
        {
            Path = path.Trim(),
            Recursive = true,
            IsPaused = false
        };

        await _settingsRepository.AddWatchedFolderAsync(folder);
        await LoadWatchedFoldersAsync();

        // Iniciar inmediatamente la vigilancia y el escaneo en segundo plano para descubrir
        // los libros ya existentes en la carpeta sin requerir pulsar ningún botón manual.
        _ = Task.Run(async () =>
        {
            try
            {
                await Services.AppServices.WatcherService.RefreshWatchersAsync();
                ContentType? targetType = null;
                if (folder.Path.Contains("Libro", StringComparison.OrdinalIgnoreCase) ||
                    folder.Path.Contains("Book", StringComparison.OrdinalIgnoreCase))
                {
                    targetType = ContentType.Book;
                }
                else if (folder.Path.Contains("Manga", StringComparison.OrdinalIgnoreCase) ||
                         folder.Path.Contains("Comic", StringComparison.OrdinalIgnoreCase))
                {
                    targetType = ContentType.Manga;
                }

                await _scannerService.ScanFolderAsync(folder.Path, folder.Recursive, targetContentType: targetType);
                folder.LastScanned = DateTime.UtcNow;
                await _settingsRepository.UpdateWatchedFolderAsync(folder);
                Services.AppServices.WatcherService.NotifyLibraryChanged();
            }
            catch { }
        });
    }

    [RelayCommand]
    public async Task TogglePauseFolderAsync(WatchedFolder? folder)
    {
        if (folder == null) return;
        folder.IsPaused = !folder.IsPaused;
        await _settingsRepository.UpdateWatchedFolderAsync(folder);
        await LoadWatchedFoldersAsync();
    }

    [RelayCommand]
    public async Task DeleteWatchedFolderAsync(WatchedFolder? folder)
    {
        if (folder == null) return;
        await _settingsRepository.DeleteWatchedFolderAsync(folder.Id);
        await LoadWatchedFoldersAsync();
    }

    [RelayCommand]
    public async Task AddExclusionAsync()
    {
        if (string.IsNullOrWhiteSpace(NewExclusionPattern)) return;

        var exc = new ExcludedPattern
        {
            Pattern = NewExclusionPattern.Trim(),
            Type = (ExclusionType)NewExclusionType
        };

        await _settingsRepository.AddExcludedPatternAsync(exc);
        NewExclusionPattern = string.Empty;
        await LoadExcludedPatternsAsync();
    }

    [RelayCommand]
    public async Task DeleteExclusionAsync(ExcludedPattern? pattern)
    {
        if (pattern == null) return;
        await _settingsRepository.DeleteExcludedPatternAsync(pattern.Id);
        await LoadExcludedPatternsAsync();
    }

    [RelayCommand]
    public async Task RestoreHiddenBookAsync(Book? book)
    {
        if (book == null) return;
        await _bookRepository.SetHiddenAsync(book.Id, false);
        await LoadHiddenBooksAsync();
    }

    [RelayCommand]
    public async Task StartScanAsync()
    {
        if (IsScanning) return;

        IsScanning = true;
        ScanStatusText = "Analizando carpetas supervisadas...";
        _scanCts = new CancellationTokenSource();

        var progress = new Progress<ScanProgressReport>(report =>
        {
            if (report.IsCompleted)
            {
                ScanStatusText = $"Análisis completado: {report.FilesAdded} añadidos, {report.FilesSkipped} omitidos.";
            }
            else
            {
                ScanStatusText = $"Procesando: {report.FilesProcessed}/{report.FilesDiscovered} ({report.FilesAdded} añadidos)";
            }
        });

        try
        {
            // El escaneo es intensivo en E/S y CPU (enumeración, detección, metadatos,
            // portadas). Se ejecuta en un hilo de fondo para NO bloquear la interfaz.
            // 'Progress<T>' se creó en el hilo de UI, así que cada reporte se publica
            // de vuelta en la UI de forma segura.
            await Task.Run(
                () => _scannerService.ScanAllWatchedFoldersAsync(progress, _scanCts.Token),
                _scanCts.Token);
        }
        catch (OperationCanceledException)
        {
            ScanStatusText = "Análisis cancelado por el usuario.";
        }
        catch (Exception ex)
        {
            ScanStatusText = $"Error durante el escaneo: {ex.Message}";
        }
        finally
        {
            IsScanning = false;
        }
    }

    [RelayCommand]
    public void CancelScan()
    {
        _scanCts?.Cancel();
    }

    public async Task ExportBackupAsync(string targetFilePath)
    {
        await _bookRepository.ExportLibraryBackupAsync(targetFilePath);
    }

    public async Task ImportBackupAsync(string sourceFilePath)
    {
        await _bookRepository.ImportLibraryBackupAsync(sourceFilePath);
        await LoadHiddenBooksAsync();
    }

    public bool RegisterWindowsIntegration()
    {
        return MangaReader.Infrastructure.Services.WindowsIntegrationService.RegisterFileAssociations();
    }

    [RelayCommand]
    public async Task OptimizeLibraryAsync()
    {
        IsOptimizing = true;
        OptimizationStatus = AppServices.Loc.IsSpanish ? "Optimizando base de datos y limpiando portadas..." : "Optimizing database and cleaning covers...";
        try
        {
            int freed = await _bookRepository.OptimizeLibraryAsync(DataPaths.CoversPath);
            OptimizationStatus = AppServices.Loc.IsSpanish
                ? $"Optimización completada. Base de datos compactada y {freed} portadas huérfanas liberadas."
                : $"Optimization completed. Database compacted and {freed} orphaned covers cleaned up.";
        }
        catch (Exception ex)
        {
            OptimizationStatus = (AppServices.Loc.IsSpanish ? "Error al optimizar: " : "Optimization error: ") + ex.Message;
        }
        finally
        {
            IsOptimizing = false;
        }
    }

    [RelayCommand]
    public async Task CheckUpdatesAsync()
    {
        IsCheckingUpdates = true;
        UpdateStatusText = AppServices.Loc.IsSpanish ? "Comprobando actualizaciones..." : "Checking for updates...";
        UpdateUrl = null;

        try
        {
            var res = await UpdateCheckService.CheckForUpdatesAsync();
            if (res.HasUpdate)
            {
                UpdateStatusText = AppServices.Loc.IsSpanish
                    ? $"¡Nueva versión disponible: v{res.LatestVersion}!"
                    : $"New version available: v{res.LatestVersion}!";
                UpdateUrl = res.ReleaseUrl;
            }
            else
            {
                UpdateStatusText = AppServices.Loc.IsSpanish
                    ? $"Estás al día (v{UpdateCheckService.CurrentVersion})."
                    : $"You're up to date (v{UpdateCheckService.CurrentVersion}).";
            }
        }
        catch (Exception ex)
        {
            UpdateStatusText = (AppServices.Loc.IsSpanish ? "Error al comprobar: " : "Check error: ") + ex.Message;
        }
        finally
        {
            IsCheckingUpdates = false;
        }
    }

    public async Task ResetDatabaseAsync()
    {
        _scanCts?.Cancel();

        // 1. Eliminar todos los libros de la base de datos
        var books = await _bookRepository.GetAllAsync();
        foreach (var b in books)
        {
            await _bookRepository.DeleteAsync(b.Id);
        }

        // 2. Eliminar todas las carpetas supervisadas
        var folders = await _settingsRepository.GetWatchedFoldersAsync();
        foreach (var f in folders)
        {
            await _settingsRepository.DeleteWatchedFolderAsync(f.Id);
        }

        // 3. Limpiar archivos de portadas en caché
        try
        {
            var coversPath = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MangaEpubReader",
                "Covers");
            if (System.IO.Directory.Exists(coversPath))
            {
                var files = System.IO.Directory.GetFiles(coversPath);
                foreach (var file in files)
                {
                    try { System.IO.File.Delete(file); } catch { }
                }
            }
        }
        catch { }

        await LoadWatchedFoldersAsync();
        await LoadHiddenBooksAsync();
    }

    public async Task<bool> CreateBackupAsync(string destinationPath)
    {
        return await Task.Run(() =>
        {
            try
            {
                if (System.IO.File.Exists(destinationPath))
                {
                    System.IO.File.Delete(destinationPath);
                }

                using var zip = System.IO.Compression.ZipFile.Open(destinationPath, System.IO.Compression.ZipArchiveMode.Create);

                // 1. Respaldar la base de datos SQLite
                if (System.IO.File.Exists(DataPaths.DatabasePath))
                {
                    zip.CreateEntryFromFile(DataPaths.DatabasePath, "library.db");
                }

                // 2. Respaldar las portadas personalizadas y de categorías
                if (System.IO.Directory.Exists(DataPaths.CoversPath))
                {
                    var files = System.IO.Directory.GetFiles(DataPaths.CoversPath, "*.*", System.IO.SearchOption.AllDirectories);
                    foreach (var file in files)
                    {
                        string relative = System.IO.Path.GetRelativePath(DataPaths.CoversPath, file);
                        zip.CreateEntryFromFile(file, System.IO.Path.Combine("Covers", relative));
                    }
                }

                return true;
            }
            catch
            {
                return false;
            }
        });
    }

    public async Task<bool> RestoreBackupAsync(string sourcePath)
    {
        return await Task.Run(async () =>
        {
            try
            {
                if (!System.IO.File.Exists(sourcePath)) return false;

                string tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"yomu_restore_{Guid.NewGuid():N}");
                System.IO.Compression.ZipFile.ExtractToDirectory(sourcePath, tempDir, true);

                string dbFile = System.IO.Path.Combine(tempDir, "library.db");
                if (!System.IO.File.Exists(dbFile))
                {
                    try { System.IO.Directory.Delete(tempDir, true); } catch { }
                    return false;
                }

                // Liberar conexiones activas de SQLite
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                await Task.Delay(150);

                // Reemplazar base de datos
                System.IO.File.Copy(dbFile, DataPaths.DatabasePath, true);

                // Restaurar portadas
                string coversSrc = System.IO.Path.Combine(tempDir, "Covers");
                if (System.IO.Directory.Exists(coversSrc))
                {
                    System.IO.Directory.CreateDirectory(DataPaths.CoversPath);
                    var files = System.IO.Directory.GetFiles(coversSrc, "*.*", System.IO.SearchOption.AllDirectories);
                    foreach (var file in files)
                    {
                        string dest = System.IO.Path.Combine(DataPaths.CoversPath, System.IO.Path.GetFileName(file));
                        System.IO.File.Copy(file, dest, true);
                    }
                }

                try { System.IO.Directory.Delete(tempDir, true); } catch { }

                await LoadWatchedFoldersAsync();
                await LoadHiddenBooksAsync();
                return true;
            }
            catch
            {
                return false;
            }
        });
    }
}
