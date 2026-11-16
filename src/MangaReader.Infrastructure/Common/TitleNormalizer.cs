using System.Text;
using System.Text.RegularExpressions;

namespace MangaReader.Infrastructure.Common;

/// <summary>
/// Normaliza títulos de archivos hacia un nombre de serie buscable en APIs
/// ("301-310 Black Clover [Esp]" -> "black clover") y puntúa la similitud
/// entre títulos para elegir la mejor coincidencia.
/// </summary>
public static partial class TitleNormalizer
{
    // Rangos y números de capítulo/tomo sueltos: "301-310", "c.142", "Cap. 5", "Vol. 11"
    [GeneratedRegex(@"(\b(?:cap|cap[íi]tulo|chapter|ch|tomo|vol|volumen|vol\.?)\s*\.?\s*\d+(?:\.\d+)?\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ChapterWordsRegex();

    [GeneratedRegex(@"\b\d{1,4}\s*(?:-|–|al)\s*\d{1,4}\b", RegexOptions.CultureInvariant)]
    private static partial Regex NumberRangeRegex();

    [GeneratedRegex(@"\b\d{1,4}\b", RegexOptions.CultureInvariant)]
    private static partial Regex BareNumberRegex();

    // Corchetes y paréntesis con su contenido: "[Esp]", "(2020)", "{HD}"
    [GeneratedRegex(@"[\[\(\{][^\]\)\}]*[\]\)\}]", RegexOptions.CultureInvariant)]
    private static partial Regex BracketedRegex();

    // Caracteres no alfanuméricos (salvo espacios)
    [GeneratedRegex(@"[^\p{L}\p{N}\s]+", RegexOptions.CultureInvariant)]
    private static partial Regex PunctuationRegex();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceRegex();

    // Palabras de relleno que no aportan al reconocimiento de la serie
    private static readonly HashSet<string> Stopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        "es", "esp", "espanol", "español", "manga", "manhwa", "webtoon", "scan", "raw",
        "espana", "latino", "latin", "castellano", "completo", "hd", "pdf", "cbz", "cbr"
    };

    /// <summary>Convierte un nombre de archivo/título en un nombre de serie limpio y minúsculo.</summary>
    public static string Normalize(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;

        var text = input.Replace('_', ' ').Replace('+', ' ');
        text = BracketedRegex().Replace(text, " ");
        text = ChapterWordsRegex().Replace(text, " ");
        text = NumberRangeRegex().Replace(text, " ");
        text = BareNumberRegex().Replace(text, " ");
        text = PunctuationRegex().Replace(text, " ");
        text = WhitespaceRegex().Replace(text, " ").Trim();

        var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                         .Where(t => !Stopwords.Contains(t));

        var sb = new StringBuilder();
        foreach (var token in tokens)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(token.ToLowerInvariant());
        }
        return sb.ToString();
    }

    /// <summary>
    /// Puntúa la similitud [0..1] entre dos títulos ya normalizados.
    /// Combina coincidencia exacta, contención y Jaccard de tokens.
    /// </summary>
    public static double Similarity(string normalizedA, string normalizedB)
    {
        if (string.IsNullOrEmpty(normalizedA) || string.IsNullOrEmpty(normalizedB)) return 0;
        if (normalizedA == normalizedB) return 1;

        var a = normalizedA.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var b = normalizedB.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (a.Length == 0 || b.Length == 0) return 0;

        // Contención: "black clover" ⊂ "black clover parte 2"
        var setA = new HashSet<string>(a, StringComparer.Ordinal);
        var setB = new HashSet<string>(b, StringComparer.Ordinal);
        var intersection = setA.Intersect(setB).Count();
        var union = setA.Union(setB).Count();
        double jaccard = (double)intersection / union;

        double containment = (double)intersection / Math.Min(setA.Count, setB.Count);

        // Una cadena contiene a la otra por completo (secuencia de tokens)
        double substringBonus = 0;
        string shorter = a.Length <= b.Length ? normalizedA : normalizedB;
        string longer = a.Length <= b.Length ? normalizedB : normalizedA;
        if (longer.Contains(shorter, StringComparison.Ordinal)) substringBonus = 0.25;

        return Math.Min(1.0, Math.Max(jaccard, containment * 0.9) + substringBonus);
    }

    /// <summary>Similitud normalizando ambas cadenas automáticamente.</summary>
    public static double Score(string rawA, string rawB) => Similarity(Normalize(rawA), Normalize(rawB));
}
