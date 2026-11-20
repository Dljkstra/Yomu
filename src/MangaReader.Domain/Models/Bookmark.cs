namespace MangaReader.Domain.Models;

/// <summary>
/// Marcador rápido de lectura en páginas de manga, cómic o libro.
/// </summary>
public class Bookmark
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string BookId { get; set; } = string.Empty;
    public int PageNumber { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public string DisplayText => string.IsNullOrWhiteSpace(Note) ? $"Página {PageNumber}" : $"Pág. {PageNumber} — {Note}";
    public string FormattedDate => CreatedAt.ToLocalTime().ToString("g");
}
