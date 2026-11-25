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
    private readonly SemaphoreSlim _watcherLock = new(1, 1);

    private sealed class SyncScanProgress : IProgress<ScanProgressReport>
    {
        private readonly Action<ScanProgressReport> _handler;
        public SyncScanProgress(Action<ScanProgressReport> handler) => _handler = handler;
        public void Report(ScanProgressReport value) => _handler(value);
    }

    public event Action? OnLibraryChanged;

    public void NotifyLibraryChanged() => OnLibraryChanged?.Invoke();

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

        // Escaneo inicial en segundo plano de todas las carpetas vigiladas:
        // si la carpeta ya tenía libros o se agregaron mientras la app estaba cerrada,
        // se descubren y añaden de forma transparente sin requerir pulsar ningún botón.
        _ = ScanAllFoldersInBackgroundAsync();
    }

    public async Task ScanAllFoldersInBackgroundAsync()
    {
        try
        {
            var watchedFolders = await _settingsRepository.GetWatchedFoldersAsync();
            bool anyAdded = false;
            foreach (var folder in watchedFolders.Where(f => !f.IsPaused && Directory.Exists(f.Path)))
            {
                var progress = new SyncScanProgress(r =>
                {
                    if (r.FilesAdded > 0) anyAdded = true;
                });

                ContentType? targetType = null;
                if (folder.Path.Contains("Libro", StringComparison.OrdinalIgnoreCase) ||
                    folder.Path.Contains("Book", StringComparison.OrdinalIgnoreCase) ||
                    folder.Path.Contains("Novel", StringComparison.OrdinalIgnoreCase))
                {
                    targetType = ContentType.Book;
                }
                else if (folder.Path.Contains("Manga", StringComparison.OrdinalIgnoreCase) ||
                         folder.Path.Contains("Comic", StringComparison.OrdinalIgnoreCase))
                {
                    targetType = ContentType.Manga;
                }

                await _scannerService.ScanFolderAsync(folder.Path, folder.Recursive, progress, default, targetType);
            }

            if (anyAdded)
            {
                OnLibraryChanged?.Invoke();
            }
        }
        catch
        {
            // Ignorar errores en escaneo proactivo de inicio
        }
    }

    public async Task RefreshWatchersAsync()
    {
        await _watcherLock.WaitAsync();
        try
        {
            StopWatchers();

            var watchedFolders = await _settingsRepository.GetWatchedFoldersAsync();
            foreach (var folder in watchedFolders.Where(f => !f.IsPaused && Directory.Exists(f.Path)))
            {
                try
                {
                    var watcher = new FileSystemWatcher(folder.Path)
                    {
                        IncludeSubdirectories = folder.Recursive,
                        NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName |
                                       NotifyFilters.LastWrite | NotifyFilters.Size |
                                       NotifyFilters.CreationTime,
                        InternalBufferSize = 65536,
                        EnableRaisingEvents = true
                    };

                    watcher.Created += (s, e) => OnFileSystemEvent(e.FullPath);
                    watcher.Changed += (s, e) => OnFileSystemEvent(e.FullPath);
                    watcher.Renamed += (s, e) => OnFileRenamed(e.OldFullPath, e.FullPath);
                    watcher.Deleted += (s, e) => OnFileDeleted(e.FullPath);
                    watcher.Error += (s, e) =>
                    {
                        _ = Task.Run(async () =>
                        {
                            await Task.Delay(2000);
                            await RefreshWatchersAsync();
                            await ScanAllFoldersInBackgroundAsync();
                        });
                    };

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
        finally
        {
            _watcherLock.Release();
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

    private void OnFileSystemEvent(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;

        // Si se agregó o modificó una subcarpeta completa dentro de la carpeta vigilada:
        if (Directory.Exists(path))
        {
            _pendingDebounceTimers.AddOrUpdate(path,
                p => new Timer(async _ =>
                {
                    _pendingDebounceTimers.TryRemove(p, out var t);
                    t?.Dispose();
                    try
                    {
                        await _scannerService.ScanFolderAsync(p, recursive: true);
                        OnLibraryChanged?.Invoke();
                    }
                    catch { /* Ignorar errores transitorios en escaneo de subcarpeta */ }
                }, null, 1500, Timeout.Infinite),
                (p, existingTimer) =>
                {
                    existingTimer.Change(1500, Timeout.Infinite);
                    return existingTimer;
                });
            return;
        }

        var ext = Path.GetExtension(path);
        if (string.IsNullOrEmpty(ext)) return;

        // Descartar de inmediato archivos temporales, imágenes sueltas o no soportados:
        // el watcher solo indexa documentos (PDF/EPUB/cómics), nunca imágenes individuales.
        if (path.EndsWith(".crdownload", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".part", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".download", StringComparison.OrdinalIgnoreCase) ||
            !FileDetectionService.DocumentExtensions.Contains(ext))
        {
            return;
        }

        // Debounce para esperar a que termine de escribirse/copiarse el archivo
        _pendingDebounceTimers.AddOrUpdate(path,
            p => new Timer(async _ => await ProcessDiscoveredFileAsync(p), null, 1500, Timeout.Infinite),
            (p, existingTimer) =>
            {
                existingTimer.Change(1500, Timeout.Infinite);
                return existingTimer;
            });
    }

    private async Task ProcessDiscoveredFileAsync(string filePath, int retryCount = 0)
    {
        _pendingDebounceTimers.TryRemove(filePath, out var timer);
        timer?.Dispose();

        try
        {
            if (!File.Exists(filePath)) return;

            // Comprobar si el archivo aún está bloqueado por copia en progreso en Windows
            if (!IsFileReady(filePath))
            {
                if (retryCount < 6)
                {
                    _pendingDebounceTimers.AddOrUpdate(filePath,
                        p => new Timer(async _ => await ProcessDiscoveredFileAsync(p, retryCount + 1), null, 1500, Timeout.Infinite),
                        (p, existingTimer) =>
                        {
                            existingTimer.Change(1500, Timeout.Infinite);
                            return existingTimer;
                        });
                    return;
                }
            }

            // Comprobar si ya está en la biblioteca
            if (await _bookRepository.ExistsByPathAsync(filePath)) return;

            var detection = await _detectionService.DetectFileAsync(filePath);
            if (detection.Format == FormatType.Unknown) return;

            string quickHash = _detectionService.ComputeQuickHash(filePath);
            var existingByHash = await _bookRepository.GetByQuickHashAsync(quickHash);
            if (existingByHash != null) return;

            var fileInfo = new FileInfo(filePath);

            ContentType contentType = detection.SuggestedContentType;
            if (filePath.Contains("Libro", StringComparison.OrdinalIgnoreCase) ||
                filePath.Contains("Book", StringComparison.OrdinalIgnoreCase) ||
                filePath.Contains("Novel", StringComparison.OrdinalIgnoreCase))
            {
                contentType = ContentType.Book;
            }
            else if (filePath.Contains("Manga", StringComparison.OrdinalIgnoreCase) ||
                     filePath.Contains("Comic", StringComparison.OrdinalIgnoreCase))
            {
                contentType = ContentType.Manga;
            }

            var book = new Book
            {
                FilePath = filePath,
                FileName = fileInfo.Name,
                FileSize = fileInfo.Length,
                DateAdded = DateTime.UtcNow,
                Format = detection.Format,
                ContentType = contentType,
                Title = Path.GetFileNameWithoutExtension(fileInfo.Name),
                QuickHash = quickHash
            };

            // Extracción completa de metadatos (título, autor, capítulos, etc.)
            await _scannerService.PopulateMetadataAsync(book);

            // Generación de portada
            await _coverService.GetOrCreateCoverAsync(book);

            await _bookRepository.AddAsync(book);

            // Notificar a las vistas que la biblioteca se actualizó automáticamente
            OnLibraryChanged?.Invoke();
        }
        catch (IOException)
        {
            // Reintentar si hubo conflicto de E/S por copia activa
            if (retryCount < 6)
            {
                _pendingDebounceTimers.AddOrUpdate(filePath,
                    p => new Timer(async _ => await ProcessDiscoveredFileAsync(p, retryCount + 1), null, 1500, Timeout.Infinite),
                    (p, existingTimer) =>
                    {
                        existingTimer.Change(1500, Timeout.Infinite);
                        return existingTimer;
                    });
            }
        }
        catch
        {
            // Proteger de excepciones transitorias
        }
    }

    private static bool IsFileReady(string path)
    {
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return stream.Length > 0;
        }
        catch
        {
            return false;
        }
    }

    private void OnFileDeleted(string filePath)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                var book = await _bookRepository.GetByPathAsync(filePath);
                if (book != null)
                {
                    await _bookRepository.DeleteAsync(book.Id);
                    OnLibraryChanged?.Invoke();
                }
            }
            catch { }
        });
    }

    private void OnFileRenamed(string oldPath, string newPath)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                var book = await _bookRepository.GetByPathAsync(oldPath);
                if (book != null)
                {
                    book.FilePath = newPath;
                    book.FileName = Path.GetFileName(newPath);
                    await _bookRepository.UpdateAsync(book);
                    OnLibraryChanged?.Invoke();
                }
                else
                {
                    OnFileSystemEvent(newPath);
                }
            }
            catch { }
        });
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
            await _scannerService.ScanFolderAsync(mangaFolder, true, targetContentType: ContentType.Manga);
            await _scannerService.ScanFolderAsync(booksFolder, true, targetContentType: ContentType.Book);
            OnLibraryChanged?.Invoke();
        });

        return (mangaFolder, booksFolder);
    }
}
