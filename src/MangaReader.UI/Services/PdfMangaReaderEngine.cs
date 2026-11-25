using System.IO;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using Windows.Data.Pdf;
using Windows.Storage.Streams;

namespace MangaReader.UI.Services;

public class PdfMangaReaderEngine : IMangaReaderEngine
{
    // Ancho máximo de renderizado: renderizar a resolución nativa de páginas grandes
    // producía decenas de MB por página; 2160 px cubre pantallas 4K con zoom.
    private const uint MaxRenderWidth = 2160;

    private string? _filePath;
    private FileStream? _fileStream;
    private IRandomAccessStream? _randomAccessStream;
    private PdfDocument? _pdfDocument;
    private readonly List<MangaPageInfo> _pages = new();

    // Caché LRU de páginas en memoria limitado por cantidad y bytes (96 MB)
    private readonly Dictionary<int, byte[]> _memoryCache = new();
    private readonly LinkedList<(int Page, int Bytes)> _lruList = new();
    private readonly Dictionary<int, LinkedListNode<(int Page, int Bytes)>> _lruNodes = new();
    private long _cachedBytes;
    private const int MaxCacheCount = 6;
    private const long MaxCacheBytes = 96L * 1024 * 1024;
    private readonly object _cacheLock = new();

    // Renderizados PDF no son seguros en paralelo: gate + deduplicación de peticiones
    private readonly SemaphoreSlim _renderGate = new(1, 1);
    private readonly Dictionary<int, Task<byte[]?>> _inFlight = new();
    private readonly object _inFlightLock = new();

    public IReadOnlyList<MangaPageInfo> Pages => _pages;
    public int TotalPages => _pages.Count;
    public ComicInfo? ComicInfo => null;

    public async Task<bool> LoadAsync(string filePath, CancellationToken cancellationToken = default)
    {
        Close();
        if (!File.Exists(filePath)) return false;

        try
        {
            _filePath = filePath;
            _fileStream = File.Open(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            _randomAccessStream = _fileStream.AsRandomAccessStream();
            _pdfDocument = await PdfDocument.LoadFromStreamAsync(_randomAccessStream);

            int count = (int)_pdfDocument.PageCount;
            for (int i = 0; i < count; i++)
            {
                _pages.Add(new MangaPageInfo
                {
                    Index = i + 1,
                    DisplayName = $"Página {i + 1}",
                    EntryName = $"{i}"
                });
            }

            return count > 0;
        }
        catch
        {
            Close();
            return false;
        }
    }

    public Task<byte[]?> GetPageBytesAsync(int pageIndex, CancellationToken cancellationToken = default)
    {
        if (_pdfDocument == null) return Task.FromResult<byte[]?>(null);
        if (pageIndex < 1 || pageIndex > _pages.Count) return Task.FromResult<byte[]?>(null);

        lock (_cacheLock)
        {
            if (_memoryCache.TryGetValue(pageIndex, out var cached))
            {
                if (_lruNodes.TryGetValue(pageIndex, out var node))
                {
                    _lruList.Remove(node);
                    _lruNodes[pageIndex] = _lruList.AddFirst(node.Value);
                }
                return Task.FromResult<byte[]?>(cached);
            }
        }

        lock (_inFlightLock)
        {
            if (_inFlight.TryGetValue(pageIndex, out var running))
            {
                return running;
            }
        }

        var renderTask = RenderPageAsync(pageIndex, cancellationToken);
        lock (_inFlightLock)
        {
            _inFlight[pageIndex] = renderTask;
        }
        return TrackCompletionAsync(pageIndex, renderTask);
    }

    private async Task<byte[]?> TrackCompletionAsync(int pageIndex, Task<byte[]?> task)
    {
        try
        {
            return await task;
        }
        finally
        {
            lock (_inFlightLock)
            {
                if (_inFlight.TryGetValue(pageIndex, out var current) && ReferenceEquals(current, task))
                {
                    _inFlight.Remove(pageIndex);
                }
            }
        }
    }

    private async Task<byte[]?> RenderPageAsync(int pageIndex, CancellationToken cancellationToken)
    {
        if (_pdfDocument == null) return null;
        if (pageIndex < 1 || pageIndex > _pages.Count) return null;

        await _renderGate.WaitAsync(cancellationToken);
        try
        {
            using var page = _pdfDocument.GetPage((uint)(pageIndex - 1));
            using var memStream = new InMemoryRandomAccessStream();

            // Renderizar a ancho acotado en lugar de resolución nativa: hasta 8x menos memoria por página.
            // El ancho del PDF está en puntos (72 dpi); se usa 2x como mínimo para pantallas HiDPI.
            uint targetWidth = (uint)Math.Clamp(page.Size.Width * 2.0, 1.0, (double)MaxRenderWidth);
            var options = new PdfPageRenderOptions
            {
                DestinationWidth = targetWidth,
                BackgroundColor = Microsoft.UI.Colors.White
            };

            await page.RenderToStreamAsync(memStream, options);

            using var reader = new DataReader(memStream.GetInputStreamAt(0));
            await reader.LoadAsync((uint)memStream.Size);
            byte[] bytes = new byte[memStream.Size];
            reader.ReadBytes(bytes);

            if (bytes.Length == 0)
            {
                return null;
            }

            lock (_cacheLock)
            {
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

            return bytes;
        }
        catch
        {
            return null;
        }
        finally
        {
            _renderGate.Release();
        }
    }

    public async Task PreloadAsync(int pageIndex, CancellationToken cancellationToken = default)
    {
        try
        {
            await GetPageBytesAsync(pageIndex, cancellationToken);
        }
        catch
        {
            // Precarga optimista: el render principal reintentará si falla.
        }
    }

    public async Task<Stream?> GetPageStreamAsync(int pageIndex, CancellationToken cancellationToken = default)
    {
        var bytes = await GetPageBytesAsync(pageIndex, cancellationToken);
        if (bytes == null || bytes.Length == 0) return null;
        return new MemoryStream(bytes);
    }

    public void Close()
    {
        _pdfDocument = null;
        _randomAccessStream?.Dispose();
        _randomAccessStream = null;
        _fileStream?.Dispose();
        _fileStream = null;
        _pages.Clear();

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
    }
}
