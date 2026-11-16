namespace MangaReader.Domain.Models;

/// <summary>
/// Anotación del lector de libros (EPUB): un resaltado con color, una nota o una
/// cita guardada sobre un fragmento de texto de un capítulo concreto.
/// El campo <see cref="Locator"/> guarda en JSON la posición por texto
/// (índice de párrafo + offsets + contexto) para poder re-aplicar el resaltado
/// al volver a renderizar el capítulo, sin depender del layout.
/// </summary>
public class Annotation
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string BookId { get; set; } = string.Empty;
    public string ChapterId { get; set; } = string.Empty;
    public string? ChapterTitle { get; set; }

    /// <summary>Texto seleccionado/citado tal cual.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>Clave de color del resaltado (yellow|green|blue|pink) o null si es solo cita/nota.</summary>
    public string? ColorKey { get; set; }

    /// <summary>Nota opcional asociada a la selección.</summary>
    public string? Note { get; set; }

    /// <summary>Localizador en JSON ({blocks:[{pidx,start,end}], text, prefix, suffix}).</summary>
    public string? Locator { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>True si debe pintarse como resaltado de color en la página.</summary>
    public bool IsHighlight => !string.IsNullOrWhiteSpace(ColorKey);
}
