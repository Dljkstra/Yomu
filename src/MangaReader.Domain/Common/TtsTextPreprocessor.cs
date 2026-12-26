using System.Text.RegularExpressions;

namespace MangaReader.Domain.Common;

/// <summary>
/// Preprocesa texto literario (guiones de diálogo, comillas angulares, puntos suspensivos)
/// para que los motores neuronales TTS respeten pausas naturales en comas y puntos,
/// y divide párrafos largos en oraciones cortas para reducir la latencia de síntesis.
/// </summary>
public static partial class TtsTextPreprocessor
{
    [GeneratedRegex(@"[\r\n\t]+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex MultiSpaceRegex();

    [GeneratedRegex(@"^\s*(?:[\*\-~—–•·=#§_]\s*){3,}$")]
    private static partial Regex DecorativeLineRegex();

    [GeneratedRegex(@"\.{4,}\s*\d{0,4}")]
    private static partial Regex DotLeaderRegex();

    [GeneratedRegex(@"(?:,\s*){2,}")]
    private static partial Regex RepeatedCommaRegex();

    public static string NormalizeForSpeech(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;

        string s = text.Trim();

        // Ignorar líneas puramente decorativas / separadores de escena (***, * * *, ~ ~ ~, — — —)
        if (DecorativeLineRegex().IsMatch(s)) return string.Empty;

        // Limpiar puntos guía de índices (ej. "Capítulo 1 ............ 12")
        s = DotLeaderRegex().Replace(s, ", ");

        // Comillas angulares y dobles tipo << >> / « »
        s = s.Replace("<<", " ").Replace(">>", " ")
             .Replace("«", " ").Replace("»", " ")
             .Replace("“", " ").Replace("”", " ");

        // Guiones de diálogo al inicio o en incisos (—Es hora... —dijo.)
        if (s.StartsWith('—') || s.StartsWith('–'))
            s = s[1..].TrimStart();
        s = s.Replace(" —", ", ").Replace("— ", ", ").Replace("—", ", ");
        s = s.Replace(" –", ", ").Replace("– ", ", ").Replace("–", ", ");

        // Puntos suspensivos y separadores
        s = s.Replace("...", ", ").Replace("…", ", ");
        s = s.Replace(";", ", ");

        s = RepeatedCommaRegex().Replace(s, ", ");
        s = WhitespaceRegex().Replace(s, " ");
        s = MultiSpaceRegex().Replace(s, " ").Trim().TrimStart(',', ' ').TrimEnd();

        if (!s.Any(char.IsLetterOrDigit))
            return string.Empty;

        return s;
    }

    /// <summary>
    /// Normaliza un encabezado (h1–h6) añadiendo cierre tonal si no tiene puntuación final.
    /// </summary>
    public static string PrepareHeadingForSpeech(string? text)
    {
        string normalized = NormalizeForSpeech(text);
        if (string.IsNullOrEmpty(normalized)) return string.Empty;

        char last = normalized[^1];
        if (last is not ('.' or '!' or '?' or ':'))
        {
            normalized = normalized.TrimEnd(',') + ".";
        }

        return normalized;
    }

    /// <summary>
    /// Divide párrafos largos en oraciones completas (~140 caracteres máx.)
    /// sin cortar jamás en comas, para que cada síntesis sea rápida (&lt;1.5s) y natural.
    /// </summary>
    public static List<string> SplitIntoSentences(string normalizedText, int maxChunkLength = 140)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(normalizedText)) return result;

        if (normalizedText.Length <= maxChunkLength)
        {
            result.Add(normalizedText);
            return result;
        }

        int start = 0;
        var current = new System.Text.StringBuilder();

        for (int i = 0; i < normalizedText.Length; i++)
        {
            char c = normalizedText[i];
            if (c == '.' || c == '!' || c == '?')
            {
                while (i + 1 < normalizedText.Length && (normalizedText[i + 1] == '!' || normalizedText[i + 1] == '?' || normalizedText[i + 1] == '.'))
                    i++;

                string sentence = normalizedText.Substring(start, i - start + 1).Trim();
                start = i + 1;

                if (sentence.Length > 0)
                {
                    if (current.Length > 0 && current.Length + 1 + sentence.Length > maxChunkLength)
                    {
                        result.Add(current.ToString());
                        current.Clear();
                    }
                    if (current.Length > 0) current.Append(' ');
                    current.Append(sentence);
                }
            }
        }

        if (start < normalizedText.Length)
        {
            string tail = normalizedText.Substring(start).Trim();
            if (tail.Length > 0)
            {
                if (current.Length > 0 && current.Length + 1 + tail.Length > maxChunkLength)
                {
                    result.Add(current.ToString());
                    current.Clear();
                }
                if (current.Length > 0) current.Append(' ');
                current.Append(tail);
            }
        }

        if (current.Length > 0)
            result.Add(current.ToString());

        return result;
    }
}
