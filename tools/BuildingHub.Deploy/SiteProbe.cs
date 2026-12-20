using System.Net.Http.Json;
using System.Text.Json;

namespace BuildingHub.Deploy;

/// <summary>What the site answers: whether <c>/health/ready</c> passes, and the version <c>system/info</c> reports.</summary>
internal sealed record SiteState(bool Ready, string? Version, string Detail)
{
    /// <summary>The build adds <c>+&lt;commit&gt;</c> to the informational version; the release number is what counts.</summary>
    public bool Runs(string version) =>
        Ready && Version is not null
        && (Version == version || Version.StartsWith(version + "+", StringComparison.Ordinal));
}

internal interface ISiteProbe
{
    Task<SiteState> ProbeAsync(CancellationToken cancellationToken);
}

internal sealed class HttpSiteProbe(Uri url, HttpClient http) : ISiteProbe
{
    private readonly Uri _site = url.AbsoluteUri.EndsWith('/') ? url : new Uri(url.AbsoluteUri + "/");

    public async Task<SiteState> ProbeAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var health = await http.GetAsync(new Uri(_site, "health/ready"), cancellationToken);
            if (!health.IsSuccessStatusCode)
            {
                return new SiteState(false, null, $"/health/ready answers {(int)health.StatusCode}");
            }

            using var info = await http.GetFromJsonAsync<JsonDocument>(new Uri(_site, "api/buildinghub/v1/system/info"), cancellationToken);
            var version = info?.RootElement.GetProperty("version").GetString();
            return new SiteState(true, version, $"ready, version {version}");
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested
            && e is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException or TaskCanceledException)
        {
            return new SiteState(false, null, e.Message);
        }
    }
}
