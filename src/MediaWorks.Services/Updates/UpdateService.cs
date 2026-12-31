using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace MediaWorks.Services.Updates;

public enum ReleaseChannel { Stable, Beta }

public sealed record ReleaseInfo(
    string Version,
    string Tag,
    string? Notes,
    string PageUrl,
    string? AssetUrl,
    bool IsPrerelease,
    DateTime PublishedAt);

/// <summary>
/// Auto-update via GitHub Releases: checa a release mais recente do canal escolhido
/// e compara com a versão em execução. Download/instalação via Velopack quando o
/// app for empacotado (vpk); enquanto isso, direciona para a página/asset da release.
/// </summary>
public class UpdateService
{
    private const string Repo = "anducore/anducore-mw";
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var h = new HttpClient();
        h.DefaultRequestHeaders.UserAgent.ParseAdd("MediaWorks-Updater");
        h.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return h;
    }

    public async Task<ReleaseInfo?> CheckAsync(
        ReleaseChannel channel, Version current, CancellationToken ct = default)
    {
        var releases = await Http.GetFromJsonAsync<List<GitHubRelease>>(
            $"https://api.github.com/repos/{Repo}/releases", ct);
        if (releases is null || releases.Count == 0)
            return null;

        var candidate = releases
            .Where(r => !r.Draft)
            .Where(r => channel == ReleaseChannel.Beta || !r.Prerelease)
            .Select(r => new { R = r, V = ParseVersion(r.TagName) })
            .Where(x => x.V is not null)
            .OrderByDescending(x => x.V)
            .FirstOrDefault();

        if (candidate is null || candidate.V! <= current)
            return null;

        var asset = candidate.R.Assets?.FirstOrDefault(a =>
            a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
            a.Name.EndsWith(".msix", StringComparison.OrdinalIgnoreCase));

        return new ReleaseInfo(
            candidate.V!.ToString(),
            candidate.R.TagName,
            candidate.R.Body,
            candidate.R.HtmlUrl,
            asset?.BrowserDownloadUrl,
            candidate.R.Prerelease,
            candidate.R.PublishedAt);
    }

    private static Version? ParseVersion(string tag)
    {
        var v = tag.TrimStart('v', 'V');
        // remove sufixo de canal (ex.: -beta, -beta.2)
        var dash = v.IndexOf('-');
        if (dash >= 0) v = v[..dash];
        return Version.TryParse(v, out var parsed) ? parsed : null;
    }

    private sealed class GitHubRelease
    {
        [JsonPropertyName("tag_name")] public string TagName { get; set; } = "";
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("body")] public string? Body { get; set; }
        [JsonPropertyName("html_url")] public string HtmlUrl { get; set; } = "";
        [JsonPropertyName("prerelease")] public bool Prerelease { get; set; }
        [JsonPropertyName("draft")] public bool Draft { get; set; }
        [JsonPropertyName("published_at")] public DateTime PublishedAt { get; set; }
        [JsonPropertyName("assets")] public List<GitHubAsset>? Assets { get; set; }
    }

    private sealed class GitHubAsset
    {
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("browser_download_url")] public string BrowserDownloadUrl { get; set; } = "";
    }
}
