using System.Text.RegularExpressions;

namespace MangaReader.Domain.Common;

/// <summary>
/// Some online sources (notably AniList) return the synopsis as Markdown, with
/// HTML tags, [text](url) links, **emphasis** and ___ rules left in. This turns
/// that into clean prose, and detects leftovers of raw Markdown still stored in
/// the database so they can be healed the next time the file is opened.
/// </summary>
public static class SynopsisSanitizer
{
    private static readonly Regex HtmlTag = new(@"<[^>]+>", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex ImageLink = new(@"!\[[^\]]*\]\([^)]*\)", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex TextLink = new(@"\[([^\]]*)\]\([^)]*\)", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Heading = new(@"(?m)^\s{0,3}#{1,6}\s*", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex HorizontalRule = new(@"(?m)^\s*[-_*]{3,}\s*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex InlineSpaces = new(@"[ \t]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex BlankLines = new(@"(\s*\n\s*){2,}", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Reduces a possibly-Markdown synopsis to clean prose. Returns null if nothing is left.</summary>
    public static string? Clean(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = raw;

        // 1. Strip loose HTML tags
        s = HtmlTag.Replace(s, " ");

        // 2. Decode HTML entities (&nbsp;, &quot;, &#39;, &aacute;, etc.)
        s = System.Net.WebUtility.HtmlDecode(s);

        // 3. Links [text](url) -> text; images ![alt](url) -> ""
        s = ImageLink.Replace(s, " ");
        s = TextLink.Replace(s, "$1");

        // 4. Horizontal rules on their own line (___, ---, ***) — done before
        //    emphasis mangling so "___" is not reduced to a stray "_".
        s = HorizontalRule.Replace(s, " ");
        s = s.Replace("___", string.Empty);

        // 5. Emphasis markers and headings
        s = s.Replace("**", "").Replace("__", "");
        s = Heading.Replace(s, "");

        // 6. Common HTML entities fallbacks
        s = s.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&amp;", "&")
             .Replace("&quot;", "\"").Replace("&#039;", "'").Replace("&rsquo;", "'").Replace("&nbsp;", " ");

        // 7. Collapse spaces and repeated line breaks
        s = InlineSpaces.Replace(s, " ");
        s = BlankLines.Replace(s, "\n");
        s = s.Trim();

        return s.Length > 0 ? s : null;
    }

    /// <summary>
    /// Detects leftovers of uncleaned HTML/Markdown in a stored synopsis,
    /// a sign that it should be re-sanitized.
    /// </summary>
    public static bool LooksLikeRawMarkdown(string? text)
        => !string.IsNullOrWhiteSpace(text)
        && (text.Contains('<', StringComparison.Ordinal)
            || text.Contains("&nbsp;", StringComparison.OrdinalIgnoreCase)
            || text.Contains("&quot;", StringComparison.OrdinalIgnoreCase)
            || text.Contains("**", StringComparison.Ordinal)
            || text.Contains("](", StringComparison.Ordinal)
            || text.Contains("___", StringComparison.Ordinal)
            || HorizontalRule.IsMatch(text));
}
