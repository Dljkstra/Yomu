using System.Text.Json;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using MangaReader.Infrastructure.Common;

namespace MangaReader.Infrastructure.CoverProviders;

/// <summary>
/// Open Library (Internet Archive): búsqueda sin clave y portadas por ID
/// (covers.openlibrary.org/b/id/{cover_i}-L.jpg, gran tamaño ~600px+).
/// </summary>
public sealed class OpenLibraryCoverProvider : HttpCoverProviderBase
{
    public const double MinSimilarity = 0.55;

    public override string Name => "OpenLibrary";

    public override bool Supports(ContentType contentType) => contentType == ContentType.Book;

    public override async Task<CoverCandidate?> FindBestCoverAsync(
        string title, string? author, ContentType contentType, CancellationToken cancellationToken = default)
    {
        string query = TitleNormalizer.Normalize(title);
        if (query.Length < 2) return null;

        string search = string.IsNullOrWhiteSpace(author) ? title : $"{title} {author}";
        string url = "https://openlibrary.org/search.json" +
                     $"?q={Uri.EscapeDataString(search)}&limit=6" +
                     "&fields=title,cover_i,first_publish_year";

        using var doc = await GetJsonAsync(url, cancellationToken);
        if (doc == null) return null;

        if (!doc.RootElement.TryGetProperty("docs", out var docs) || docs.ValueKind != JsonValueKind.Array)
            return null;

        CoverCandidate? best = null;
        foreach (var item in docs.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (!item.TryGetProperty("title", out var t)) continue;
                string? remoteTitle = t.GetString();
                if (remoteTitle == null) continue;

                double score = TitleNormalizer.Similarity(query, TitleNormalizer.Normalize(remoteTitle));
                if (score < MinSimilarity || (best != null && score <= best.Score)) continue;

                if (!item.TryGetProperty("cover_i", out var coverId)) continue;
                long coverI = coverId.ValueKind == JsonValueKind.Number ? coverId.GetInt64() : 0;
                if (coverI <= 0) continue;

                best = new CoverCandidate($"https://covers.openlibrary.org/b/id/{coverI}-L.jpg", "openlibrary", score);
            }
            catch (JsonException) { /* seguir con el siguiente */ }
        }

        return best;
    }
}
