namespace MangaReader.Domain.Models;

/// <summary>
/// Estado de indexación OCR del texto de las páginas de un manga (o cualquier
/// libro leído como imagen). Se guarda por libro para que la UI sepa si conviene
/// ofrecer "Indexar" o "Volver a indexar" y mostrar el progreso.
/// </summary>
public enum OcrIndexStatus
{
    None = 0,
    InProgress = 1,
    Complete = 2,
    Failed = 3
}

/// <summary>
/// Caja normalizada (0..1) de una palabra reconocida sobre la página. Reservado
/// para la fase de anotación por región; la búsqueda full-page solo usa el texto.
/// </summary>
public readonly record struct OcrWordBox(string Text, double X, double Y, double Width, double Height);

/// <summary>Resultado de reconocer una página: texto completo y, si se dispone, las cajas por palabra.</summary>
public sealed record OcrPageResult(string FullText, IReadOnlyList<OcrWordBox> Words);

/// <summary>Fila de texto OCR almacenada para una página concreta de un libro.</summary>
public sealed class PageTextRecord
{
    public string BookId { get; set; } = string.Empty;
    public int PageIndex { get; set; }
    public string Lang { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public DateTime IndexedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Estado de indexación de un libro completo.</summary>
public sealed class OcrBookState
{
    public string BookId { get; set; } = string.Empty;
    public string? Lang { get; set; }
    public int TotalPages { get; set; }
    public int IndexedPages { get; set; }
    public OcrIndexStatus Status { get; set; } = OcrIndexStatus.None;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Una coincidencia devuelta por la búsqueda de contenido.</summary>
public sealed class PageTextHit
{
    public string BookId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int PageIndex { get; set; }
    public string PageLabel => $"· p. {PageIndex}";
    /// <summary>Fragmento de texto con la coincidencia (puede contener marcadores &lt;b&gt;).</summary>
    public string Snippet { get; set; } = string.Empty;
}

/// <summary>Progreso de una sesión de indexación OCR (para informar a la UI).</summary>
public sealed class IndexProgress
{
    public int Done { get; set; }
    public int Total { get; set; }
    public string BookId { get; set; } = string.Empty;
    public bool IsCompleted { get; set; }
}
