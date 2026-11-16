using System.Collections.Concurrent;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;

namespace MangaReader.Infrastructure.Services;

public class LibraryWatcherService
{
    private readonly ISettingsRepository _settingsRepository;
    private readonly IFolderScannerService _scannerService;
    private readonly IBookRepository _bookRepository;
    private readonly IFileDetectionService _detectionService;
    private readonly ICoverService _coverService;

    private readonly List<FileSystemWatcher> _watchers = new();
    private readonly ConcurrentDictionary<string, Timer> _pendingDebounceTimers = new();

    public event Action? OnLibraryChanged;

    public LibraryWatcherService(
        ISettingsRepository settingsRepository,
        IFolderScannerService scannerService,
        IBookRepository bookRepository,
        IFileDetectionService detectionService,
        ICoverService coverService)
    {
        _settingsRepository = settingsRepository;
        _scannerService = scannerService;
        _bookRepository = bookRepository;
        _detectionService = detectionService;
        _coverService = coverService;
    }

    public async Task StartAsync()
    {
        await RefreshWatchersAsync();
    }

    public async Task RefreshWatchersAsync()
    {
        StopWatchers();

        try
        {
            var watchedFolders = await _settingsRepository.GetWatchedFoldersAsync();
            foreach (var folder in watchedFolders.Where(f => !f.IsPaused && Directory.Exists(f.Path)))
            {
                try
                {
                    var watcher = new FileSystemWatcher(folder.Path)
                    {
                        IncludeSubdirectories = folder.Recursive,
                        NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                        EnableRaisingEvents = true
                    };

                    watcher.Created += (s, e) => OnFileCreatedOrChanged(e.FullPath);
                    watcher.Renamed += (s, e) => OnFileCreatedOrChanged(e.FullPath);

                    _watchers.Add(watcher);
                }
                catch
                {
                    // Carpeta inaccesible o error de permisos
                }
            }
        }
        catch
        {
            // Error al leer configuración
        }
    }

    public void StopWatchers()
    {
        foreach (var watcher in _watchers)
        {
            try
            {
                watcher.EnableRaisingEvents = false;
                watcher.Dispose();
            }
            catch { }
        }
        _watchers.Clear();
    }

    private void OnFileCreatedOrChanged(string filePath)
    {
        var ext = Path.GetExtension(filePath);
        if (string.IsNullOrEmpty(ext)) return;

        // Descartar de inmediato archivos temporales, imágenes sueltas o no soportados:
        // el watcher solo indexa documentos (PDF/EPUB/cómics), nunca imágenes individuales.
        if (filePath.EndsWith(".crdownload", StringComparison.OrdinalIgnoreCase) ||
            filePath.EndsWith(".part", StringComparison.OrdinalIgnoreCase) ||
            filePath.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
            !FileDetectionService.DocumentExtensions.Contains(ext))
        {
            return;
        }

        // Debounce para esperar a que termine de escribirse el archivo (ej. descarga o copia en progreso)
        _pendingDebounceTimers.AddOrUpdate(filePath,
            path => new Timer(async _ => await ProcessDiscoveredFileAsync(path), null, 2500, Timeout.Infinite),
            (path, existingTimer) =>
            {
                existingTimer.Change(2500, Timeout.Infinite);
                return existingTimer;
            });
    }

    private async Task ProcessDiscoveredFileAsync(string filePath)
    {
        _pendingDebounceTimers.TryRemove(filePath, out var timer);
        timer?.Dispose();

        try
        {
            if (!File.Exists(filePath)) return;

            // Comprobar si ya está en la biblioteca
            if (await _bookRepository.ExistsByPathAsync(filePath)) return;

            var detection = await _detectionService.DetectFileAsync(filePath);
            if (detection.Format == FormatType.Unknown) return;

            string quickHash = _detectionService.ComputeQuickHash(filePath);
            var existingByHash = await _bookRepository.GetByQuickHashAsync(quickHash);
            if (existingByHash != null) return;

            var fileInfo = new FileInfo(filePath);
            var book = new Book
            {
                FilePath = filePath,
                FileName = fileInfo.Name,
                FileSize = fileInfo.Length,
                DateAdded = DateTime.UtcNow,
                Format = detection.Format,
                ContentType = detection.SuggestedContentType,
                Title = Path.GetFileNameWithoutExtension(fileInfo.Name),
                QuickHash = quickHash
            };

            await _coverService.GetOrCreateCoverAsync(book);
            await _bookRepository.AddAsync(book);

            // Notificar a las vistas que la biblioteca se actualizó automáticamente
            OnLibraryChanged?.Invoke();
        }
        catch
        {
            // Proteger de excepciones de bloqueo de archivo temporal
        }
    }

    public async Task<(string mangaFolder, string booksFolder)> SetupDefaultRecommendedFoldersAsync()
    {
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var baseFolder = Path.Combine(docs, "Yomu");
        var mangaFolder = Path.Combine(baseFolder, "Manga");
        var booksFolder = Path.Combine(baseFolder, "Libros");

        Directory.CreateDirectory(mangaFolder);
        Directory.CreateDirectory(booksFolder);

        var existing = await _settingsRepository.GetWatchedFoldersAsync();

        if (!existing.Any(f => f.Path.Equals(mangaFolder, StringComparison.OrdinalIgnoreCase)))
        {
            await _settingsRepository.AddWatchedFolderAsync(new WatchedFolder
            {
                Path = mangaFolder,
                Recursive = true
            });
        }

        if (!existing.Any(f => f.Path.Equals(booksFolder, StringComparison.OrdinalIgnoreCase)))
        {
            await _settingsRepository.AddWatchedFolderAsync(new WatchedFolder
            {
                Path = booksFolder,
                Recursive = true
            });
        }

        await RefreshWatchersAsync();

        // Escaneo inicial de las nuevas carpetas
        _ = Task.Run(async () =>
        {
            await _scannerService.ScanFolderAsync(mangaFolder, true);
            await _scannerService.ScanFolderAsync(booksFolder, true);
            OnLibraryChanged?.Invoke();
        });

        return (mangaFolder, booksFolder);
    }
}
