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

    public static string NormalizeForSpeech(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;

        string s = text.Trim();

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

        s = WhitespaceRegex().Replace(s, " ");
        s = MultiSpaceRegex().Replace(s, " ").Trim();
        return s;
    }

    /// <summary>
    /// Divide un párrafo en oraciones cortas (máx. ~180 caracteres) para que el motor
    /// neuronal empiece a hablar en &lt;250 ms y mantenga pausas naturales.
    /// </summary>
    public static List<string> SplitIntoSentences(string normalizedText, int maxChunkLength = 180)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(normalizedText)) return result;

        int start = 0;
        for (int i = 0; i < normalizedText.Length; i++)
        {
            char c = normalizedText[i];
            bool isSentenceEnd = c == '.' || c == '!' || c == '?';
            bool isSoftSplit = (c == ',' || c == ':') && (i - start >= maxChunkLength / 2);

            if (isSentenceEnd || isSoftSplit)
            {
                // Incluir signos de cierre pegados (ej. !?, ")
                while (i + 1 < normalizedText.Length && (normalizedText[i + 1] == '!' || normalizedText[i + 1] == '?' || normalizedText[i + 1] == '.'))
                    i++;

                string chunk = normalizedText.Substring(start, i - start + 1).Trim();
                if (chunk.Length > 0)
                    result.Add(chunk);
                start = i + 1;
            }
        }

        if (start < normalizedText.Length)
        {
            string tail = normalizedText.Substring(start).Trim();
            if (tail.Length > 0)
                result.Add(tail);
        }

        return result;
    }
}
