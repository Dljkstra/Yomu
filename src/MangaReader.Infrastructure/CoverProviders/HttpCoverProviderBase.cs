using System.Net.Http;
using System.Text.Json;
using MangaReader.Domain.Interfaces;
using MangaReader.Domain.Models;

namespace MangaReader.Infrastructure.CoverProviders;

/// <summary>
/// Base para proveedores HTTP de portadas: HttpClient compartido con
/// User-Agent identificable (requisito explícito de MangaDex) y helpers JSON.
/// </summary>
public abstract class HttpCoverProviderBase : ICoverProvider
{
    protected static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            UseCookies = false
        };
        var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(12)
        };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
            "Yomu/1.0 (personal offline manga/EPUB reader; not a bot)");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json, image/*, */*");
        return client;
    }

    public abstract string Name { get; }

    public abstract bool Supports(ContentType contentType);

    public abstract Task<CoverCandidate?> FindBestCoverAsync(
        string title, string? author, ContentType contentType, CancellationToken cancellationToken = default);

    /// <summary>Descarga JSON con protección de errores; null si falla cualquier paso.</summary>
    protected static async Task<JsonDocument?> GetJsonAsync(string url, CancellationToken ct)
    {
        try
        {
            using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode) return null;
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        }
        catch
        {
            return null;
        }
    }

    protected static async Task<JsonDocument?> PostJsonAsync(
        string url, string jsonBody, string contentTypeHeader, CancellationToken ct)
    {
        try
        {
            using var content = new StringContent(jsonBody, System.Text.Encoding.UTF8, contentTypeHeader);
            using var response = await Http.PostAsync(url, content, ct);
            if (!response.IsSuccessStatusCode) return null;
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Descarga bytes de una imagen con límite de tamaño (5 MB).</summary>
    public static async Task<byte[]?> DownloadImageAsync(string url, CancellationToken ct)
    {
        try
        {
            using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode) return null;

            long length = response.Content.Headers.ContentLength ?? -1;
            if (length > 5 * 1024 * 1024) return null;

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var ms = new MemoryStream();
            byte[] buffer = new byte[81920];
            int total = 0, read;
            while ((read = await stream.ReadAsync(buffer, ct)) > 0)
            {
                ms.Write(buffer, 0, read);
                total += read;
                if (total > 5 * 1024 * 1024) return null; // el servidor mintió con Content-Length
            }
            return ms.ToArray();
        }
        catch
        {
            return null;
        }
    }
}
