using System.Text.Json;
using MangaReader.Domain.Common;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using MangaReader.Infrastructure.Common;

namespace MangaReader.Infrastructure.CoverProviders;

/// <summary>
/// AniList GraphQL: sin API key (~90 peticiones/min). Compara contra los tres
/// títulos que expone (romaji, inglés y nativo), lo que rescue coincidencias
/// cuando el archivo está en español o con el título alternativo.
/// </summary>
public sealed class AniListCoverProvider : HttpCoverProviderBase
{
    public const double MinSimilarity = 0.5;

    private const string Query = """
        {"query":"query($s:String){Page(perPage:6){media(search:$s,type:MANGA,sort:SEARCH_MATCH){title{romaji english native}coverImage{large}description genres staff(perPage:5){edges{role node{name{displayName}}}}}}}}",
         "variables":{"s":"__SEARCH__"}}
        """;

    public override string Name => "AniList";

    public override bool Supports(ContentType contentType) => contentType == ContentType.Manga;

    public override async Task<CoverCandidate?> FindBestCoverAsync(
        string title, string? author, ContentType contentType, CancellationToken cancellationToken = default)
    {
        string query = TitleNormalizer.Normalize(title);
        if (query.Length < 2) return null;

        // AniList busca mejor con el título tal cual que normalizado
        string body = Query.Replace("__SEARCH__", JsonEncodedText.Encode(title).ToString());

        using var doc = await PostJsonAsync("https://graphql.anilist.co", body, "application/json", cancellationToken);
        if (doc == null) return null;

        try
        {
            var media = doc.RootElement
                .GetProperty("data").GetProperty("Page").GetProperty("media");
            if (media.ValueKind != JsonValueKind.Array) return null;

            CoverCandidate? best = null;
            foreach (var m in media.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var titles = m.GetProperty("title");
                double score = new[] { "romaji", "english", "native" }
                    .Select(k => titles.TryGetProperty(k, out var t) ? t.GetString() : null)
                    .Where(s => !string.IsNullOrEmpty(s))
                    .Select(s => TitleNormalizer.Similarity(query, TitleNormalizer.Normalize(s!)))
                    .DefaultIfEmpty(0)
                    .Max();

                if (score < MinSimilarity || (best != null && score <= best.Score)) continue;

                string? cover = m.GetProperty("coverImage").GetProperty("large").GetString();
                if (string.IsNullOrEmpty(cover)) continue;

                best = new CoverCandidate(cover, "anilist", score,
                    Description: SynopsisSanitizer.Clean(GetOptionalString(m, "description")),
                    Author: ExtractAniListAuthor(m),
                    Genre: ExtractAniListGenres(m));
            }
            return best;
        }
        catch (KeyNotFoundException) { return null; }
        catch (JsonException) { return null; }
    }

    private static string? GetOptionalString(JsonElement obj, string prop)
        => obj.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    private static string? ExtractAniListAuthor(JsonElement m)
    {
        if (!m.TryGetProperty("staff", out var staff) ||
            !staff.TryGetProperty("edges", out var edges) || edges.ValueKind != JsonValueKind.Array)
            return null;

        string? story = null;
        string? any = null;
        foreach (var edge in edges.EnumerateArray())
        {
            var role = GetOptionalString(edge, "role");
            if (!edge.TryGetProperty("node", out var node) ||
                !node.TryGetProperty("name", out var nameEl))
                continue;
            var display = GetOptionalString(nameEl, "displayName");
            if (string.IsNullOrWhiteSpace(display)) continue;

            any ??= display;
            if (!string.IsNullOrEmpty(role) &&
                (role.Contains("Story", StringComparison.OrdinalIgnoreCase) ||
                 role.Contains("Original Creator", StringComparison.OrdinalIgnoreCase) ||
                 role.Contains("Novel", StringComparison.OrdinalIgnoreCase)))
            {
                story = display;
                break;
            }
        }
        return story ?? any;
    }

    private static string? ExtractAniListGenres(JsonElement m)
    {
        if (!m.TryGetProperty("genres", out var genres) || genres.ValueKind != JsonValueKind.Array)
            return null;
        var names = genres.EnumerateArray()
            .Where(g => g.ValueKind == JsonValueKind.String)
            .Select(g => g.GetString())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Take(5)
            .ToList();
        return names.Count > 0 ? string.Join(", ", names) : null;
    }
}
