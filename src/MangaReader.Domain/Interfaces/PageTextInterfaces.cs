using MangaReader.Domain.Models;

namespace MangaReader.Domain.Interfaces;

/// <summary>
/// Persistencia y búsqueda del texto OCR de las páginas. Vive en Infrastructure
/// (SQLite). La búsqueda usa FTS5 cuando está disponible y cae a LIKE en caso contrario.
/// </summary>
public interface IPageTextRepository
{
    /// <summary>True si el motor SQLite expone FTS5 (decide la estrategia de búsqueda).</summary>
    bool FtsAvailable { get; }

    /// <summary>Inserta o reemplaza el texto de una página (y sincroniza el índice FTS).</summary>
    Task UpsertPageAsync(PageTextRecord record, CancellationToken cancellationToken = default);

    /// <summary>¿Está ya indexada esta página en el idioma dado?</summary>
    Task<bool> HasPageAsync(string bookId, int pageIndex, string lang, CancellationToken cancellationToken = default);

    Task<OcrBookState?> GetStateAsync(string bookId, CancellationToken cancellationToken = default);
    Task SaveStateAsync(OcrBookState state, CancellationToken cancellationToken = default);

    /// <summary>Búsqueda global en el contenido de todos los libros (o de un tipo).</summary>
    Task<List<PageTextHit>> SearchAsync(string query, ContentType? scope, int limit = 50, CancellationToken cancellationToken = default);

    /// <summary>Búsqueda dentro de un libro concreto (para el "buscar en este cómic").</summary>
    Task<List<PageTextHit>> SearchInBookAsync(string bookId, string query, int limit = 200, CancellationToken cancellationToken = default);

    /// <summary>Elimina todo el texto e índice de un libro (re-indexar o borrar).</summary>
    Task ClearBookAsync(string bookId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Reconocimiento óptico de una página. La implementación real (Windows.Media.Ocr)
/// vive en la capa UI porque exige WinRT; aquí solo el contrato, para poder
/// orquestar y probar con un stub.
/// </summary>
public interface IPageTextExtractor
{
    /// <summary>Hay motor de OCR utilizable (idioma instalado, SO compatible).</summary>
    bool IsAvailable { get; }

    /// <summary>Etiqueta de idioma en uso (p. ej. "es-ES").</summary>
    string LanguageTag { get; }

    /// <summary>Reconoce los bytes de una imagen de página. Null si no es posible.</summary>
    Task<OcrPageResult?> ExtractAsync(byte[] pageImage, CancellationToken cancellationToken = default);
}

/// <summary>
/// Capa compartida de preparación de imagen de página (caché + normalización).
/// La usan el OCR hoy y, más adelante, la super-resolución y la anotación por región.
/// </summary>
public interface IPageImageProcessor
{
    /// <summary>Devuelve los bytes listos para OCR (normalizados/cacheados) a partir de los crudos.</summary>
    Task<byte[]?> PrepareForOcrAsync(string bookId, int pageIndex, byte[] rawBytes, CancellationToken cancellationToken = default);
}
