using System.IO.Compression;
using System.Xml.Serialization;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using MangaReader.Infrastructure.Common;
using SharpCompress.Archives;
using SharpCompress.Archives.Rar;
using SharpCompress.Archives.SevenZip;
using SharpCompress.Common;

namespace MangaReader.Engines;

/// <summary>
/// Motor de lectura de cómics/manga (CBZ, CBR, CB7, carpeta de imágenes).
/// Optimizaciones: contenedor abierto durante toda la sesión, búsqueda de
/// entradas en O(1), caché LRU limitada por bytes, desduplicación de
/// peticiones concurrentes y precarga de páginas adyacentes.
/// </summary>
public class MangaReaderEngine : IMangaReaderEngine
{
    private static readonly HashSet<string> ValidExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp", ".avif"
    };

    // XmlSerializer genera códigos de compilación dinámica: se instancia una sola vez.
    private static readonly XmlSerializer ComicInfoSerializer = new(typeof(ComicInfo));

    private string? _filePath;
    private FormatType _format;
    private readonly List<MangaPageInfo> _pages = new();
    private ComicInfo? _comicInfo;

    // Contenedores abiertos durante la sesión (evita reabrir/recorrear el archivo por página)
    private ZipArchive? _zipArchive;
    private IArchive? _sharpArchive; // RarArchive o SevenZipArchive
    private Dictionary<string, IArchiveEntry>? _sharpEntryLookup;

    // Los streams de entrada de SharpCompress/Zip no son seguros para lecturas concurrentes
    private readonly SemaphoreSlim _archiveGate = new(1, 1);

    // Caché LRU de bytes decodificados limitado por cantidad y memoria (64 MB)
    private readonly Dictionary<int, byte[]> _memoryCache = new();
    private readonly LinkedList<(int Page, int Bytes)> _lruList = new();
    private readonly Dictionary<int, LinkedListNode<(int Page, int Bytes)>> _lruNodes = new();
    private long _cachedBytes;
    private const int MaxCacheCount = 12;
    private const long MaxCacheBytes = 64L * 1024 * 1024;
    private readonly object _cacheLock = new();

    // Tareas de extracción en curso: evita extraer dos veces la misma página concurrente
    private readonly Dictionary<int, Task<byte[]?>> _inFlight = new();
    private readonly object _inFlightLock = new();

    public IReadOnlyList<MangaPageInfo> Pages => _pages;
    public int TotalPages => _pages.Count;
    public ComicInfo? ComicInfo => _comicInfo;

    public async Task<bool> LoadAsync(string filePath, CancellationToken cancellationToken = default)
    {
        Close();
        _filePath = filePath;

        if (Directory.Exists(filePath))
        {
            _format = FormatType.ImageFolder;
            return await Task.Run(() => LoadFromFolder(filePath), cancellationToken).ConfigureAwait(false);
        }

        if (!File.Exists(filePath)) return false;

        string ext = Path.GetExtension(filePath);
        if (ext.Equals(".cbr", StringComparison.OrdinalIgnoreCase))
        {
            _format = FormatType.Cbr;
            return await Task.Run(() => LoadFromRar(filePath), cancellationToken).ConfigureAwait(false);
        }
        if (ext.Equals(".cb7", StringComparison.OrdinalIgnoreCase))
        {
            _format = FormatType.Cb7;
            return await Task.Run(() => LoadFrom7z(filePath), cancellationToken).ConfigureAwait(false);
        }

        // Por defecto tratar como CBZ / ZIP
        _format = FormatType.Cbz;
        return await Task.Run(() => LoadFromZip(filePath), cancellationToken).ConfigureAwait(false);
    }

    private bool LoadFromFolder(string folderPath)
    {
        try
        {
            var files = Directory.EnumerateFiles(folderPath, "*.*", SearchOption.TopDirectoryOnly)
                .Where(f => ValidExtensions.Contains(Path.GetExtension(f)))
                .OrderBy(f => f, NaturalSortComparer.Instance)
                .ToList();

            for (int i = 0; i < files.Count; i++)
            {
                var fi = new FileInfo(files[i]);
                _pages.Add(new MangaPageInfo
                {
                    Index = i + 1,
                    EntryName = files[i],
                    DisplayName = fi.Name,
                    Size = fi.Length
                });
            }

            return _pages.Count > 0;
        }
        catch
        {
            return false;
        }
    }

    private bool LoadFromZip(string zipPath)
    {
        try
        {
            // El archivo permanece abierto durante toda la sesión de lectura
            _zipArchive = ZipFile.OpenRead(zipPath);

            // Intentar leer ComicInfo.xml
            var comicEntry = _zipArchive.GetEntry("ComicInfo.xml");
            if (comicEntry != null)
            {
                try
                {
                    using var stream = comicEntry.Open();
                    _comicInfo = ComicInfoSerializer.Deserialize(stream) as ComicInfo;
                }
                catch { /* ignore malformed xml */ }
            }

            var entries = _zipArchive.Entries
                .Where(e => !e.FullName.Contains("..") && ValidExtensions.Contains(Path.GetExtension(e.FullName)))
                .OrderBy(e => e.FullName, NaturalSortComparer.Instance)
                .ToList();

            for (int i = 0; i < entries.Count; i++)
            {
                _pages.Add(new MangaPageInfo
                {
                    Index = i + 1,
                    EntryName = entries[i].FullName,
                    DisplayName = Path.GetFileName(entries[i].FullName),
                    Size = entries[i].Length
                });
            }

            return _pages.Count > 0;
        }
        catch
        {
            Close();
            return false;
        }
    }

    private bool LoadFromRar(string rarPath)
    {
        try
        {
            _sharpArchive = RarArchive.OpenArchive(rarPath, SharpCompress.Readers.ReaderOptions.ForFilePath);
            return PopulateSharpEntries(_sharpArchive);
        }
        catch
        {
            Close();
            return false;
        }
    }

    private bool LoadFrom7z(string sevenZipPath)
    {
        try
        {
            _sharpArchive = SevenZipArchive.OpenArchive(sevenZipPath, SharpCompress.Readers.ReaderOptions.ForFilePath);
            return PopulateSharpEntries(_sharpArchive);
        }
        catch
        {
            Close();
            return false;
        }
    }

    private bool PopulateSharpEntries(IArchive archive)
    {
        var entries = archive.Entries
            .Where(e => !e.IsDirectory && ValidExtensions.Contains(Path.GetExtension(e.Key ?? "")))
            .OfType<IArchiveEntry>()
            .OrderBy(e => e.Key, NaturalSortComparer.Instance)
            .ToList();

        // Índice O(1) nombre -> entrada para extracción directa sin recorrido lineal
        _sharpEntryLookup = new Dictionary<string, IArchiveEntry>(entries.Count, StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < entries.Count; i++)
        {
            string key = entries[i].Key ?? $"Page_{i + 1}";
            _sharpEntryLookup[key] = entries[i];
            _pages.Add(new MangaPageInfo
            {
                Index = i + 1,
                EntryName = key,
                DisplayName = Path.GetFileName(entries[i].Key ?? ""),
                Size = entries[i].Size
            });
        }

        return _pages.Count > 0;
    }

    public async Task<Stream?> GetPageStreamAsync(int pageIndex, CancellationToken cancellationToken = default)
    {
        var bytes = await GetPageBytesAsync(pageIndex, cancellationToken);
        return bytes != null ? new MemoryStream(bytes) : null;
    }

    public Task<byte[]?> GetPageBytesAsync(int pageIndex, CancellationToken cancellationToken = default)
    {
        if (pageIndex < 1 || pageIndex > _pages.Count || string.IsNullOrEmpty(_filePath))
        {
            return Task.FromResult<byte[]?>(null);
        }

        lock (_cacheLock)
        {
            if (_memoryCache.TryGetValue(pageIndex, out var cachedBytes))
            {
                TouchLru(pageIndex);
                return Task.FromResult<byte[]?>(cachedBytes);
            }
        }

        // Desduplicar peticiones concurrentes de la misma página (p. ej. render + precarga)
        lock (_inFlightLock)
        {
            if (_inFlight.TryGetValue(pageIndex, out var running))
            {
                return running;
            }
        }

        var extractionTask = ExtractPageAsync(pageIndex, cancellationToken);

        lock (_inFlightLock)
        {
            _inFlight[pageIndex] = extractionTask;
        }

        return CompleteInFlightAsync(pageIndex, extractionTask);
    }

    private async Task<byte[]?> CompleteInFlightAsync(int pageIndex, Task<byte[]?> extractionTask)
    {
        try
        {
            return await extractionTask;
        }
        finally
        {
            lock (_inFlightLock)
            {
                if (_inFlight.TryGetValue(pageIndex, out var current) && ReferenceEquals(current, extractionTask))
                {
                    _inFlight.Remove(pageIndex);
                }
            }
        }
    }

    public async Task PreloadAsync(int pageIndex, CancellationToken cancellationToken = default)
    {
        if (pageIndex < 1 || pageIndex > _pages.Count) return;

        try
        {
            await GetPageBytesAsync(pageIndex, cancellationToken);
        }
        catch
        {
            // La precarga es optimista: si falla, el render principal lo reintentará.
        }
    }

    private async Task<byte[]?> ExtractPageAsync(int pageIndex, CancellationToken cancellationToken)
    {
        var pageInfo = _pages[pageIndex - 1];
        byte[]? bytes = null;

        switch (_format)
        {
            case FormatType.ImageFolder:
                if (File.Exists(pageInfo.EntryName))
                {
                    bytes = await File.ReadAllBytesAsync(pageInfo.EntryName, cancellationToken);
                }
                break;

            case FormatType.Cbz when _zipArchive != null:
                await _archiveGate.WaitAsync(cancellationToken);
                try
                {
                    var entry = _zipArchive.GetEntry(pageInfo.EntryName);
                    if (entry != null)
                    {
                        await using var stream = entry.Open();
                        bytes = await ReadAllAsync(stream, (int)entry.Length, cancellationToken);
                    }
                }
                finally
                {
                    _archiveGate.Release();
                }
                break;

            case FormatType.Cbr:
            case FormatType.Cb7:
                if (_sharpArchive != null && _sharpEntryLookup != null &&
                    _sharpEntryLookup.TryGetValue(pageInfo.EntryName, out var sharpEntry))
                {
                    await _archiveGate.WaitAsync(cancellationToken);
                    try
                    {
                        using var stream = sharpEntry.OpenEntryStream();
                        bytes = await ReadAllAsync(stream, (int)Math.Min(sharpEntry.Size, int.MaxValue), cancellationToken);
                    }
                    finally
                    {
                        _archiveGate.Release();
                    }
                }
                break;
        }

        if (bytes != null && bytes.Length > 0)
        {
            StoreInCache(pageIndex, bytes);
        }

        return bytes;
    }

    private static async Task<byte[]> ReadAllAsync(Stream stream, int expectedLength, CancellationToken cancellationToken)
    {
        using var ms = new MemoryStream(expectedLength > 0 ? expectedLength : 81920);
        await stream.CopyToAsync(ms, cancellationToken);
        return ms.ToArray();
    }

    private void StoreInCache(int pageIndex, byte[] bytes)
    {
        lock (_cacheLock)
        {
            // Reemplazo defensivo si la página ya estaba cacheada por otra ruta
            if (_memoryCache.ContainsKey(pageIndex))
            {
                RemoveFromCacheLocked(pageIndex);
            }

            _memoryCache[pageIndex] = bytes;
            _lruNodes[pageIndex] = _lruList.AddFirst((pageIndex, bytes.Length));
            _cachedBytes += bytes.Length;

            while ((_memoryCache.Count > MaxCacheCount || _cachedBytes > MaxCacheBytes) && _lruList.Last != null)
            {
                var (evictedPage, evictedBytes) = _lruList.Last!.Value;
                _lruList.RemoveLast();
                _lruNodes.Remove(evictedPage);
                _memoryCache.Remove(evictedPage);
                _cachedBytes -= evictedBytes;
            }
        }
    }

    private void TouchLru(int pageIndex)
    {
        if (_lruNodes.TryGetValue(pageIndex, out var node))
        {
            _lruList.Remove(node);
            _lruNodes[pageIndex] = _lruList.AddFirst((pageIndex, node.Value.Bytes));
        }
    }

    private void RemoveFromCacheLocked(int pageIndex)
    {
        if (_memoryCache.TryGetValue(pageIndex, out var old))
        {
            _cachedBytes -= old.Length;
            _memoryCache.Remove(pageIndex);
        }
        if (_lruNodes.TryGetValue(pageIndex, out var node))
        {
            _lruList.Remove(node);
            _lruNodes.Remove(pageIndex);
        }
    }

    public void Close()
    {
        _pages.Clear();
        _comicInfo = null;
        _filePath = null;
        _sharpEntryLookup = null;

        _zipArchive?.Dispose();
        _zipArchive = null;
        _sharpArchive?.Dispose();
        _sharpArchive = null;

        lock (_cacheLock)
        {
            _memoryCache.Clear();
            _lruList.Clear();
            _lruNodes.Clear();
            _cachedBytes = 0;
        }

        lock (_inFlightLock)
        {
            _inFlight.Clear();
        }
    }

    public void Dispose()
    {
        Close();
        // _archiveGate se abandona sin Dispose: espera a extracciones en vuelo para evitar
        // ObjectDisposedException en tasks de precarga aún activas.
    }
}
