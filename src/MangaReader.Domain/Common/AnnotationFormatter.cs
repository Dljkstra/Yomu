using System.Text;
using MangaReader.Domain.Models;

namespace MangaReader.Domain.Common;

/// <summary>
/// Lógica pura de formato para exportar/copiar anotaciones del lector de libros.
/// Vive en la capa de dominio (sin dependencias de UI) para poder testearse y
/// reutilizarse desde el portapapeles y la exportacion a Markdown.
/// </summary>
public static class AnnotationFormatter
{
    /// <summary>
    /// Cita individual en formato blockquote: <c>“texto” — Titulo, Capitulo</c>
    /// (con la nota anexada si la anotacion tiene una).
    /// </summary>
    public static string FormatCitation(Annotation annotation, string bookTitle)
    {
        ArgumentNullException.ThrowIfNull(annotation);

        var sb = new StringBuilder();
        sb.Append("> \"").Append(annotation.Text.Trim()).Append('"');
        if (!string.IsNullOrWhiteSpace(annotation.ChapterTitle))
            sb.Append(" — ").Append(bookTitle).Append(", ").Append(annotation.ChapterTitle);
        else
            sb.Append(" — ").Append(bookTitle);
        if (!string.IsNullOrWhiteSpace(annotation.Note))
            sb.Append("\n\nNota: ").Append(annotation.Note!.Trim());
        return sb.ToString();
    }

    /// <summary>
    /// Todas las anotaciones de un libro agrupadas por capitulo en un documento
    /// Markdown (cabecera con titulo/autor, una seccion por capitulo y cada
    /// anotacion como blockquote con su color/nota).
    /// </summary>
    public static string BuildMarkdown(string bookTitle, string? author, IEnumerable<Annotation> annotations)
    {
        ArgumentNullException.ThrowIfNull(annotations);

        var list = annotations.ToList();

        var sb = new StringBuilder();
        sb.Append("# Anotaciones de ").Append(bookTitle).Append('\n');
        if (!string.IsNullOrWhiteSpace(author))
            sb.Append("_").Append(author).Append("_\n\n");

        foreach (var group in list
                     .GroupBy(a => a.ChapterTitle ?? a.ChapterId)
                     .OrderBy(g => list.First(x => (x.ChapterTitle ?? x.ChapterId) == g.Key).CreatedAt))
        {
            sb.Append("## ").Append(string.IsNullOrWhiteSpace(group.Key) ? "Sin capítulo" : group.Key).Append("\n\n");
            foreach (var a in group.OrderBy(x => x.CreatedAt))
            {
                sb.Append("> \"").Append(a.Text.Trim()).Append("\"\n");
                if (!string.IsNullOrWhiteSpace(a.ColorKey))
                    sb.Append("> _Resaltado (").Append(a.ColorKey).Append(")_\n");
                if (!string.IsNullOrWhiteSpace(a.Note))
                    sb.Append("> Nota: ").Append(a.Note!.Trim()).Append('\n');
                sb.Append('\n');
            }
        }
        return sb.ToString();
    }
}
