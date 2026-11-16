using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;

namespace MangaReader.UI.Services;

/// <summary>
/// Orquesta el indexado OCR: pide páginas al motor, las reconoce con el extractor
/// y persiste el texto. Serializa el reconocimiento (CPU) y evita re-procesar páginas
/// ya indexadas en el idioma activo. Vive en UI porque necesita la instancia del motor.
/// </summary>
public sealed class PageTextIndexService
{
    private readonly IPageTextExtractor _extractor;
    private readonly IPageTextRepository _repo;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public PageTextIndexService(IPageTextExtractor extractor, IPageTextRepository repo)
    {
        _extractor = extractor;
        _repo = repo;
    }

    public bool IsAvailable => _extractor.IsAvailable;
    public string LanguageTag => _extractor.LanguageTag;

    /// <summary>Indexa una página si falta (disparo perezoso al leer). No lanza si no hay motor.</summary>
    public async Task IndexPageAsync(IMangaReaderEngine engine, string bookId, int pageIndex, CancellationToken cancellationToken = default)
    {
        if (!_extractor.IsAvailable) return;
        string lang = _extractor.LanguageTag;
        if (await _repo.HasPageAsync(bookId, pageIndex, lang, cancellationToken)) return;

        await _gate.WaitAsync(cancellationToken);
        try
        {
            // Re-check dentro del gate: otra tarea pudo indexarla mientras esperábamos.
            if (await _repo.HasPageAsync(bookId, pageIndex, lang, cancellationToken)) return;

            byte[]? bytes = await engine.GetPageBytesAsync(pageIndex, cancellationToken);
            if (bytes is null || bytes.Length == 0) return;

            OcrPageResult? result = await _extractor.ExtractAsync(bytes, cancellationToken);
            if (result is null) return;

            await _repo.UpsertPageAsync(new PageTextRecord
            {
                BookId = bookId,
                PageIndex = pageIndex,
                Lang = lang,
                Text = result.FullText ?? string.Empty,
                IndexedAt = DateTime.UtcNow
            }, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Indexa todas las páginas de un libro (disparo a demanda), con progreso y estado.</summary>
    public async Task IndexBookAsync(
        IMangaReaderEngine engine,
        string bookId,
        int totalPages,
        IProgress<IndexProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!_extractor.IsAvailable || totalPages <= 0) return;

        string lang = _extractor.LanguageTag;
        int done = 0;
        await SetState(bookId, lang, totalPages, done, OcrIndexStatus.InProgress);

        try
        {
            for (int page = 1; page <= totalPages; page++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await IndexPageAsync(engine, bookId, page, cancellationToken);
                done++;

                if (done % 5 == 0 || page == totalPages)
                {
                    await SetState(bookId, lang, totalPages, done, OcrIndexStatus.InProgress);
                    progress?.Report(new IndexProgress { BookId = bookId, Done = done, Total = totalPages });
                }
            }

            await SetState(bookId, lang, totalPages, done, OcrIndexStatus.Complete);
            progress?.Report(new IndexProgress { BookId = bookId, Done = done, Total = totalPages, IsCompleted = true });
        }
        catch (OperationCanceledException)
        {
            await SetState(bookId, lang, totalPages, done, OcrIndexStatus.InProgress);
            throw;
        }
        catch
        {
            await SetState(bookId, lang, totalPages, done, OcrIndexStatus.Failed);
        }
    }

    private async Task SetState(string bookId, string lang, int total, int indexed, OcrIndexStatus status)
    {
        await _repo.SaveStateAsync(new OcrBookState
        {
            BookId = bookId,
            Lang = lang,
            TotalPages = total,
            IndexedPages = indexed,
            Status = status,
            UpdatedAt = DateTime.UtcNow
        });
    }
}
