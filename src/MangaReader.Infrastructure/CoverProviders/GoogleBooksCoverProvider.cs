using System.Text.Json;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;
using MangaReader.Infrastructure.Common;

namespace MangaReader.Infrastructure.CoverProviders;

/// <summary>
/// Google Books v1: sin API key (cuota por IP). La miniatura pide zoom=3 para
/// obtener la versión de mayor resolución disponible.
/// </summary>
public sealed class GoogleBooksCoverProvider : HttpCoverProviderBase
{
    public const double MinSimilarity = 0.55;

    public override string Name => "GoogleBooks";

    public override bool Supports(ContentType contentType) => contentType == ContentType.Book;

    public override async Task<CoverCandidate?> FindBestCoverAsync(
        string title, string? author, ContentType contentType, CancellationToken cancellationToken = default)
    {
        string query = TitleNormalizer.Normalize(title);
        if (query.Length < 2) return null;

        string q = string.IsNullOrWhiteSpace(author)
            ? $"intitle:\"{title}\""
            : $"intitle:\"{title}\" inauthor:\"{author}\"";

        string url = $"https://www.googleapis.com/books/v1/volumes?q={Uri.EscapeDataString(q)}&maxResults=6&printType=books";

        using var doc = await GetJsonAsync(url, cancellationToken);
        if (doc == null) return null;

        if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            return null;

        CoverCandidate? best = null;
        foreach (var item in items.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (!item.TryGetProperty("volumeInfo", out var info)) continue;
                string? remoteTitle = info.TryGetProperty("title", out var t) ? t.GetString() : null;
                if (remoteTitle == null) continue;

                double score = TitleNormalizer.Similarity(query, TitleNormalizer.Normalize(remoteTitle));
                if (score < MinSimilarity || (best != null && score <= best.Score)) continue;

                if (!info.TryGetProperty("imageLinks", out var images) ||
                    !images.TryGetProperty("thumbnail", out var thumb)) continue;

                string? thumbnail = thumb.GetString();
                if (string.IsNullOrEmpty(thumbnail)) continue;

                // Google sirve la misma URL con mejor resolución si subimos el zoom
                string hiRes = thumbnail.Contains("zoom=1") ? thumbnail.Replace("zoom=1", "zoom=3") : thumbnail + "&zoom=3";

                best = new CoverCandidate(hiRes, "googlebooks", score);
            }
            catch (JsonException) { /* seguir con el siguiente */ }
        }

        return best;
    }
}
