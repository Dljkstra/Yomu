using System.Globalization;
using System.Text;

namespace MangaReader.Domain.Common;

/// <summary>
/// Lógica pura y sin dependencias para la búsqueda de contenido OCR: construcción
/// de la consulta FTS5 (escapada), patrón LIKE de respaldo y generación de snippets.
/// Al estar en Domain es unit-testable sin base de datos ni WinRT.
/// </summary>
public static class PageTextSearch
{
    /// <summary>
    /// Convierte una consulta de usuario en una expresión MATCH de FTS5 segura:
    /// cada término se entrecomilla (duplicando las comillas internas) y se unen
    /// con AND, de modo que todos deben aparecer. Devuelve null si no hay términos.
    /// </summary>
    public static string? BuildFtsQuery(string? rawQuery)
    {
        if (string.IsNullOrWhiteSpace(rawQuery)) return null;

        var terms = rawQuery.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                           .Select(NormalizeForSearch)
                           .Where(t => t.Length > 0)
                           .Distinct()
                           .ToList();

        if (terms.Count == 0) return null;

        // Cada término como frase entrecomillada; las comillas dobles internas se duplican.
        var quoted = terms.Select(t => "\"" + t.Replace("\"", "\"\"") + "\"");
        return string.Join(" AND ", quoted);
    }

    /// <summary>
    /// Patrón para el respaldo LIKE ('%término%' con comodines internos escapados).
    /// Se usa cuando FTS5 no está compilado en el proveedor SQLite.
    /// </summary>
    public static string BuildLikePattern(string? rawQuery)
    {
        var normalized = NormalizeForSearch(rawQuery ?? string.Empty);
        // Escapamos % y _ para que se traten como literales (ESCAPE '\' en la consulta).
        var escaped = normalized.Replace("%", "\\%").Replace("_", "\\_");
        return "%" + escaped + "%";
    }

    /// <summary>
    /// Genera un snippet de <paramref name="text"/> centrado en la primera coincidencia
    /// de <paramref name="query"/> (búsqueda insensible a mayúsculas y acentos), con
    /// el término envuelto en &lt;b&gt;…&lt;/b&gt; y elipses si se recorta.
    /// </summary>
    public static string MakeSnippet(string text, string? query, int radius = 60)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;

        var needle = NormalizeForSearch(query ?? string.Empty);
        if (needle.Length == 0)
        {
            return Truncate(text, radius, addLeadingEllipsis: false);
        }

        var (matchStart, matchEnd) = FoldedIndexOf(text, needle);
        if (matchStart < 0)
        {
            return Truncate(text, radius, addLeadingEllipsis: false);
        }

        int start = Math.Max(0, matchStart - radius);
        int end = Math.Min(text.Length, matchEnd + radius);

        var sb = new StringBuilder();
        if (start > 0) sb.Append('…');
        sb.Append(text, start, matchStart - start);
        sb.Append("<b>").Append(text, matchStart, matchEnd - matchStart).Append("</b>");
        sb.Append(text, matchEnd, end - matchEnd);
        if (end < text.Length) sb.Append('…');
        return sb.ToString();
    }

    /// <summary>Recorte simple con elipses cuando el texto excede el radio pedido.</summary>
    private static string Truncate(string text, int radius, bool addLeadingEllipsis)
    {
        int window = radius * 2;
        if (text.Length <= window) return text;
        var head = addLeadingEllipsis ? "…" : string.Empty;
        return head + text.Substring(0, window) + "…";
    }

    /// <summary>Normaliza para comparar: recorta y colapsa espacios (mantiene acentos para FTS).</summary>
    private static string NormalizeForSearch(string value) =>
        string.Join(' ', value.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// Busca <paramref name="needle"/> en <paramref name="haystack"/> ignorando mayúsculas
    /// y signos diacríticos. Devuelve el rango [start,end) en índices del texto ORIGINAL,
    /// o (-1,-1) si no aparece. Se construye un mapa carácter plegado → posición original
    /// para que el resaltado respete la longitud real del original.
    /// </summary>
    public static (int Start, int End) FoldedIndexOf(string haystack, string needle)
    {
        if (string.IsNullOrEmpty(needle) || string.IsNullOrEmpty(haystack))
            return (-1, -1);

        var foldedSb = new StringBuilder();
        var originIndex = new List<int>(haystack.Length);

        for (int i = 0; i < haystack.Length; i++)
        {
            foreach (char f in Fold(haystack[i]))
            {
                foldedSb.Append(char.ToUpperInvariant(f));
                originIndex.Add(i);
            }
        }

        var foldedHay = foldedSb.ToString();

        var foldedNeedleSb = new StringBuilder();
        foreach (char c in needle)
        {
            foreach (char f in Fold(c))
                foldedNeedleSb.Append(char.ToUpperInvariant(f));
        }
        var foldedNeedle = foldedNeedleSb.ToString();
        if (foldedNeedle.Length == 0) return (-1, -1);

        int fIdx = foldedHay.IndexOf(foldedNeedle, StringComparison.Ordinal);
        if (fIdx < 0) return (-1, -1);

        int start = originIndex[fIdx];
        int lastOrig = originIndex[fIdx + foldedNeedle.Length - 1];
        int end = lastOrig + 1;
        return (start, end);
    }

    /// <summary>Descompone un carácter (NFD) y elimina las marcas no espaciadoras (acento).</summary>
    private static IEnumerable<char> Fold(char c)
    {
        var s = c.ToString().Normalize(NormalizationForm.FormD);
        foreach (var ch in s)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                yield return ch;
        }
    }
}
