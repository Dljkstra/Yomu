using System.Text.RegularExpressions;
using MangaReader.Domain.Interfaces;

namespace MangaReader.Domain.Common;

/// <summary>
/// Resuelve títulos de capítulo legibles para el lector de libros (EPUB). Un item del
/// spine suele traer como clave el nombre del fichero (p. ej. "El_libro_split_007.html"),
/// que es feo en el índice, en las citas y en la exportación. Este helper prioriza el
/// título real declarado en la tabla de contenidos (TOC) y, si no hay, deriva un nombre
/// limpio del fichero. Es lógica pura y sin dependencias de Epub para poder testearla.
/// </summary>
public static class EpubChapterTitleResolver
{
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);

    /// <summary>Recorre el árbol del TOC (incluidos los niveles anidados) y registra el
    /// título legible de cada fichero de contenido, la primera vez que aparece.</summary>
    public static void Collect(EpubTocItem toc, IDictionary<string, string> byPath, IDictionary<string, string> byName)
    {
        if (!string.IsNullOrWhiteSpace(toc.ContentFileName) && !string.IsNullOrWhiteSpace(toc.Title))
        {
            if (!byPath.ContainsKey(toc.ContentFileName))
                byPath[toc.ContentFileName] = toc.Title;

            var name = Path.GetFileName(toc.ContentFileName);
            if (!string.IsNullOrEmpty(name) && !byName.ContainsKey(name))
                byName[name] = toc.Title;
        }

        foreach (var child in toc.Children)
            Collect(child, byPath, byName);
    }

    /// <summary>Título de un item del spine: primero el del TOC (por ruta o por nombre de
    /// fichero), si no un nombre limpio derivado del fichero, y por último "Capítulo N".</summary>
    public static string Resolve(
        string? filePath,
        string? key,
        IReadOnlyDictionary<string, string> byPath,
        IReadOnlyDictionary<string, string> byName,
        int index)
    {
        if (!string.IsNullOrWhiteSpace(filePath))
        {
            if (byPath.TryGetValue(filePath, out var byPathTitle)) return byPathTitle;

            var name = Path.GetFileName(filePath);
            if (!string.IsNullOrEmpty(name) && byName.TryGetValue(name, out var byNameTitle)) return byNameTitle;

            var cleaned = CleanFileName(name);
            if (!string.IsNullOrEmpty(cleaned)) return cleaned;
        }

        var cleanedKey = CleanFileName(key);
        if (!string.IsNullOrEmpty(cleanedKey)) return cleanedKey;

        return $"Capítulo {index + 1}";
    }

    /// <summary>Convierte "ruta/El_libro-split_007.xhtml" en "El libro split 007".</summary>
    public static string CleanFileName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;

        var s = raw;
        int slash = Math.Max(s.LastIndexOf('/'), s.LastIndexOf('\\'));
        if (slash >= 0) s = s.Substring(slash + 1);

        int dot = s.LastIndexOf('.');
        if (dot > 0) s = s.Substring(0, dot);

        s = s.Replace('_', ' ').Replace('-', ' ');
        s = Whitespace.Replace(s, " ").Trim();
        if (s.Length == 0) return string.Empty;

        return char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
