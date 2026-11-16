using System.Collections.Concurrent;
using System.Net.NetworkInformation;
using MangaReader.Domain.Common;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using MangaReader.Infrastructure.CoverProviders;

namespace MangaReader.Infrastructure.Services;

/// <summary>
/// Orquesta la búsqueda de portadas en línea:
/// · detecta conectividad antes de molestar a las APIs,
/// · respeta los rate limits de cada proveedor (intervalo mínimo entre peticiones),
/// · evita reintentos en cascada con un enfriamiento de 24 h por libro,
/// · valida y persiste la imagen vía ICoverService, y guarda el camino en la BD.
/// </summary>
public sealed class OnlineCoverSearchService : IOnlineCoverSearchService
{
    private const int MaxBatchSize = 25;                    // por disparo automático
    private static readonly TimeSpan AttemptCooldown = TimeSpan.FromHours(24);

    // Intervalo mínimo entre peticiones por proveedor (según límites documentados)
    private static readonly Dictionary<string, TimeSpan> ProviderIntervals = new()
    {
        ["MangaDex"] = TimeSpan.FromMilliseconds(260),      // ~5 req/s garantizados
        ["AniList"] = TimeSpan.FromMilliseconds(700),       // ~90 req/min
        ["OpenLibrary"] = TimeSpan.FromMilliseconds(400),   // ~3 req/s identificadas
        ["GoogleBooks"] = TimeSpan.FromMilliseconds(1100)   // cuota conservadora por IP
    };

    private readonly List<ICoverProvider> _providers;
    private readonly ICoverService _coverService;
    private readonly IBookRepository _bookRepository;

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _providerLocks = new();
    private readonly ConcurrentDictionary<string, DateTime> _lastProviderCall = new();
    private readonly ConcurrentDictionary<string, DateTime> _bookAttempts = new();
    private readonly SemaphoreSlim _batchLock = new(1, 1);

    public OnlineCoverSearchService(
        IEnumerable<ICoverProvider> providers,
        ICoverService coverService,
        IBookRepository bookRepository)
    {
        // Orden de prioridad por tipo de contenido
        _providers = providers
            .OrderBy(p => p.Name switch
            {
                "MangaDex" => 0, "AniList" => 1,          // manga
                "OpenLibrary" => 0, "GoogleBooks" => 1,   // libros
                _ => 9
            })
            .ToList();
        _coverService = coverService;
        _bookRepository = bookRepository;
    }

    public static bool HasCover(Book book) =>
        !string.IsNullOrEmpty(book.CoverPath)
        && !book.CoverPath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)
        && File.Exists(book.CoverPath);

    public async Task<bool> SearchCoverAsync(Book book, bool force = false, CancellationToken cancellationToken = default)
    {
        return await TryProvidersAsync(book, bypassCooldown: force, cancellationToken);
    }

    public async Task EnqueueMissingCoversAsync(IEnumerable<Book> books, CancellationToken cancellationToken = default)
    {
        // Un solo encolado a la vez; si otro está activo, este se pierde sin problema
        if (!await _batchLock.WaitAsync(0, cancellationToken)) return;

        try
        {
            if (!IsOnline()) return;

            var pending = books
                .Where(b => !HasCover(b))
                .Where(b => !_bookAttempts.TryGetValue(b.Id, out var last) || DateTime.UtcNow - last >= AttemptCooldown)
                .Take(MaxBatchSize)
                .ToList();

            foreach (var book in pending)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await TryProvidersAsync(book, bypassCooldown: true, cancellationToken);
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            _batchLock.Release();
        }
    }

    private async Task<bool> TryProvidersAsync(Book book, bool bypassCooldown, CancellationToken ct)
    {
        if (!IsOnline()) return false;

        if (!bypassCooldown &&
            _bookAttempts.TryGetValue(book.Id, out var last) &&
            DateTime.UtcNow - last < AttemptCooldown)
        {
            return false;
        }

        _bookAttempts[book.Id] = DateTime.UtcNow;

        foreach (var provider in _providers.Where(p => p.Supports(book.ContentType)))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await ThrottleAsync(provider.Name, ct);

                var candidate = await provider.FindBestCoverAsync(book.Title, book.Author, book.ContentType, ct);
                if (candidate == null) continue;

                // Enriquecer metadatos (sinopsis, autor, género) aunque luego falle la portada:
                // solo se rellenan los campos que estén vacíos, para no pisar datos ya curados.
                bool metadataApplied = ApplyMetadata(book, candidate);

                byte[]? imageBytes = await HttpCoverProviderBase.DownloadImageAsync(candidate.ImageUrl, ct);
                bool coverApplied = false;
                if (imageBytes != null)
                {
                    string? saved = await _coverService.SaveCoverBytesAsync(book, imageBytes, ct);
                    coverApplied = saved != null;
                }

                if (metadataApplied || coverApplied)
                {
                    await _bookRepository.UpdateAsync(book);
                    return true;
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { /* proveedor caído: probar el siguiente */ }
        }

        return false;
    }

    /// <summary>Vuelca en el libro los metadatos del candidato que aún no tenga. Devuelve si cambió algo.</summary>
    private static bool ApplyMetadata(Book book, CoverCandidate candidate)
    {
        bool changed = false;

        // Descripción: rellenar si falta, o si la guardada sigue en Markdown crudo
        // (enlaces/énfasis/reglas) y el candidato ya la trae limpia.
        if (!string.IsNullOrWhiteSpace(candidate.Description) &&
            (string.IsNullOrWhiteSpace(book.Description) || SynopsisSanitizer.LooksLikeRawMarkdown(book.Description)))
        {
            book.Description = candidate.Description;
            changed = true;
        }
        if (string.IsNullOrWhiteSpace(book.Author) && !string.IsNullOrWhiteSpace(candidate.Author))
        {
            book.Author = candidate.Author;
            changed = true;
        }
        if (string.IsNullOrWhiteSpace(book.Artist) && !string.IsNullOrWhiteSpace(candidate.Author))
        {
            book.Artist = candidate.Author;
            changed = true;
        }
        if (string.IsNullOrWhiteSpace(book.Genre) && !string.IsNullOrWhiteSpace(candidate.Genre))
        {
            book.Genre = candidate.Genre;
            changed = true;
        }

        return changed;
    }

    /// <summary>Espera lo que falte del intervalo mínimo del proveedor antes de llamarle.</summary>
    private async Task ThrottleAsync(string providerName, CancellationToken ct)
    {
        var gate = _providerLocks.GetOrAdd(providerName, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            var minInterval = ProviderIntervals.TryGetValue(providerName, out var i) ? i : TimeSpan.FromMilliseconds(500);
            var now = DateTime.UtcNow;
            if (_lastProviderCall.TryGetValue(providerName, out var lastCall))
            {
                var wait = lastCall + minInterval - now;
                if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
            }
            _lastProviderCall[providerName] = DateTime.UtcNow;
        }
        finally
        {
            gate.Release();
        }
    }

    private static bool IsOnline()
    {
        try
        {
            return NetworkInterface.GetIsNetworkAvailable();
        }
        catch
        {
            return false;
        }
    }
}
