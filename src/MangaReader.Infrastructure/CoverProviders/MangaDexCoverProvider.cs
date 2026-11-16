using System.Text.Json;
using MangaReader.Domain.Common;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using MangaReader.Infrastructure.Common;

namespace MangaReader.Infrastructure.CoverProviders;

/// <summary>
/// MangaDex API v5: portadas oficiales de manga en alta resolución.
/// Gratuita y sin API key; exige User-Agent real y ~5 peticiones/segundo por IP.
/// https://api.mangadex.org/docs/
/// </summary>
public sealed class MangaDexCoverProvider : HttpCoverProviderBase
{
    public const double MinSimilarity = 0.5;

    public override string Name => "MangaDex";

    public override bool Supports(ContentType contentType) => contentType == ContentType.Manga;

    public override async Task<CoverCandidate?> FindBestCoverAsync(
        string title, string? author, ContentType contentType, CancellationToken cancellationToken = default)
    {
        string query = TitleNormalizer.Normalize(title);
        if (query.Length < 2) return null;

        string url = $"https://api.mangadex.org/manga?title={Uri.EscapeDataString(query)}" +
                     $"&includes[]=cover_art&includes[]=author&includes[]=artist&limit=6&order[relevance]=desc";

        using var doc = await GetJsonAsync(url, cancellationToken);
        if (doc == null) return null;

        if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            return null;

        CoverCandidate? best = null;
        foreach (var manga in data.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                string? mangaId = manga.GetProperty("id").GetString();
                if (mangaId == null) continue;
                if (!manga.TryGetProperty("attributes", out var attrs)) continue;

                string? remoteTitle = ExtractMangaDexTitle(attrs);
                if (remoteTitle == null) continue;

                double score = TitleNormalizer.Similarity(query, TitleNormalizer.Normalize(remoteTitle));
                if (score < MinSimilarity || (best != null && score <= best.Score)) continue;

                string? fileName = FindCoverFileName(manga);
                if (fileName == null) continue;

                best = new CoverCandidate(
                    $"https://uploads.mangadex.org/covers/{mangaId}/{Uri.EscapeDataString(fileName)}.512.jpg",
                    "mangadex",
                    score,
                    Description: SynopsisSanitizer.Clean(ExtractMangaDexDescription(attrs)),
                    Author: ExtractMangaDexAuthor(manga),
                    Genre: ExtractMangaDexGenres(attrs));
            }
            catch (JsonException) { /* entrada malformada: seguir con la siguiente */ }
        }

        return best;
    }

    /// <summary>MangaDex expone el título como objeto {english, romaji, japanese}; tomamos el primero disponible.</summary>
    private static string? ExtractMangaDexTitle(JsonElement attrs)
    {
        if (!attrs.TryGetProperty("title", out var title) || title.ValueKind != JsonValueKind.Object)
            return null;
        foreach (var key in new[] { "english", "romaji", "ja" })
        {
            if (title.TryGetProperty(key, out var t) && t.ValueKind == JsonValueKind.String)
            {
                var s = t.GetString();
                if (!string.IsNullOrWhiteSpace(s)) return s;
            }
        }
        // Cualquier otro idioma como último recurso
        foreach (var prop in title.EnumerateObject())
        {
            if (prop.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(prop.Value.GetString()))
                return prop.Value.GetString();
        }
        return null;
    }

    /// <summary>description es {en, es, ...}; priorizamos español y luego inglés.</summary>
    private static string? ExtractMangaDexDescription(JsonElement attrs)
    {
        if (!attrs.TryGetProperty("description", out var desc) || desc.ValueKind != JsonValueKind.Object)
            return null;
        foreach (var key in new[] { "es", "es-la", "en", "en-us" })
        {
            if (desc.TryGetProperty(key, out var d) && d.ValueKind == JsonValueKind.String)
            {
                var s = d.GetString();
                if (!string.IsNullOrWhiteSpace(s)) return s.Trim();
            }
        }
        foreach (var prop in desc.EnumerateObject())
        {
            if (prop.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(prop.Value.GetString()))
                return prop.Value.GetString()!.Trim();
        }
        return null;
    }

    private static string? ExtractMangaDexAuthor(JsonElement manga)
    {
        if (!manga.TryGetProperty("relationships", out var rels) || rels.ValueKind != JsonValueKind.Array)
            return null;
        foreach (var rel in rels.EnumerateArray())
        {
            if (rel.TryGetProperty("type", out var type) &&
                (type.GetString() == "author" || type.GetString() == "artist") &&
                rel.TryGetProperty("attributes", out var a) &&
                a.TryGetProperty("name", out var name) &&
                name.ValueKind == JsonValueKind.String)
            {
                var s = name.GetString();
                if (!string.IsNullOrWhiteSpace(s)) return s.Trim();
            }
        }
        return null;
    }

    private static string? ExtractMangaDexGenres(JsonElement attrs)
    {
        if (!attrs.TryGetProperty("tags", out var tags) || tags.ValueKind != JsonValueKind.Array)
            return null;
        var names = new List<string>();
        foreach (var tag in tags.EnumerateArray())
        {
            if (tag.TryGetProperty("attributes", out var ta) &&
                ta.TryGetProperty("name", out var nm) &&
                nm.TryGetProperty("en", out var en) &&
                en.ValueKind == JsonValueKind.String)
            {
                var s = en.GetString();
                if (!string.IsNullOrWhiteSpace(s)) names.Add(s.Trim());
            }
            if (names.Count >= 5) break;
        }
        return names.Count > 0 ? string.Join(", ", names) : null;
    }

    private static string? FindCoverFileName(JsonElement manga)
    {
        if (!manga.TryGetProperty("relationships", out var rels) || rels.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var rel in rels.EnumerateArray())
        {
            if (rel.TryGetProperty("type", out var type) &&
                type.GetString() == "cover_art" &&
                rel.TryGetProperty("attributes", out var attrs) &&
                attrs.TryGetProperty("fileName", out var file))
            {
                return file.GetString();
            }
        }
        return null;
    }
}
