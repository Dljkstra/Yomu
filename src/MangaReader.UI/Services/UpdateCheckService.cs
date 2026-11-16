using System.Net.Http;
using System.Text.Json;

namespace MangaReader.UI.Services;

public class UpdateCheckResult
{
    public bool HasUpdate { get; set; }
    public string CurrentVersion { get; set; } = "1.0.0";
    public string LatestVersion { get; set; } = string.Empty;
    public string ReleaseUrl { get; set; } = string.Empty;
    public string ReleaseTitle { get; set; } = string.Empty;
    public string ReleaseNotes { get; set; } = string.Empty;
    public string? ErrorMessage { get; set; }
}

public static class UpdateCheckService
{
    public const string CurrentVersion = "1.0.0";
    private static readonly HttpClient HttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(8)
    };

    static UpdateCheckService()
    {
        HttpClient.DefaultRequestHeaders.Add("User-Agent", "Yomu-App");
        HttpClient.DefaultRequestHeaders.Add("Accept", "application/vnd.github.v3+json");
    }

    public static async Task<UpdateCheckResult> CheckForUpdatesAsync(string? owner = null, string? repo = null)
    {
        string targetOwner = string.IsNullOrWhiteSpace(owner) ? "jose-emanuel-rojas-rivas" : owner;
        string targetRepo = string.IsNullOrWhiteSpace(repo) ? "yomu" : repo;
        string url = $"https://api.github.com/repos/{targetOwner}/{targetRepo}/releases/latest";

        var result = new UpdateCheckResult
        {
            CurrentVersion = CurrentVersion
        };

        try
        {
            using var response = await HttpClient.GetAsync(url);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                // No hay releases publicadas todavía en el repositorio
                result.LatestVersion = CurrentVersion;
                result.HasUpdate = false;
                return result;
            }

            if (!response.IsSuccessStatusCode)
            {
                result.ErrorMessage = $"HTTP {(int)response.StatusCode}";
                return result;
            }

            string json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string tagName = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() ?? "" : "";
            string htmlUrl = root.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() ?? "" : "";
            string name = root.TryGetProperty("name", out var nameProp) ? nameProp.GetString() ?? "" : "";
            string body = root.TryGetProperty("body", out var bodyProp) ? bodyProp.GetString() ?? "" : "";

            result.LatestVersion = tagName.TrimStart('v', 'V');
            result.ReleaseUrl = htmlUrl;
            result.ReleaseTitle = string.IsNullOrWhiteSpace(name) ? tagName : name;
            result.ReleaseNotes = body;

            // Comparar versiones semánticas simples
            result.HasUpdate = IsNewerVersion(result.LatestVersion, CurrentVersion);
        }
        catch (Exception ex)
        {
            result.ErrorMessage = ex.Message;
        }

        return result;
    }

    private static bool IsNewerVersion(string latest, string current)
    {
        if (Version.TryParse(latest, out var vLatest) && Version.TryParse(current, out var vCurrent))
        {
            return vLatest > vCurrent;
        }
        return string.Compare(latest, current, StringComparison.OrdinalIgnoreCase) > 0;
    }
}
