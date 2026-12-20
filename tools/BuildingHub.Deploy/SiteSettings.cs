using System.Text.Json;
using System.Text.Json.Serialization;

namespace BuildingHub.Deploy;

/// <summary>
/// The site file, kept outside the repository (plan section 3): where the FTPS account and the site are. It holds no
/// password; that comes from <c>BUILDINGHUB_DEPLOY_PASSWORD</c> or a prompt.
/// </summary>
internal sealed record SiteSettings
{
    public required string Host { get; init; }

    public int Port { get; init; } = 21;

    public required string User { get; init; }

    /// <summary>The site's folder as the FTPS account sees it.</summary>
    public string RemoteRoot { get; init; } = "/";

    /// <summary>The site's public address, used for the health and version check.</summary>
    public required Uri Url { get; init; }

    /// <summary>SHA-256 of the host's certificate (hex, colons allowed), for hosts with a self-signed certificate;
    /// without it the certificate must pass normal validation.</summary>
    public string? CertificateSha256 { get; init; }

    /// <summary>How long IIS gets to stop the application after <c>app_offline.htm</c> arrives.</summary>
    public int OfflineWaitSeconds { get; init; } = 5;

    /// <summary>How long the site gets to report the new version as ready, migrations included.</summary>
    public int ReadyTimeoutSeconds { get; init; } = 300;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static SiteSettings Load(string path)
    {
        SiteSettings? site;
        try
        {
            site = JsonSerializer.Deserialize<SiteSettings>(File.ReadAllText(path), Json);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new DeployException($"Cannot read the site file {path}: {e.Message}", e);
        }

        return (site ?? throw new DeployException($"The site file {path} is empty.")).Validated();
    }

    public SiteSettings Validated()
    {
        if (string.IsNullOrWhiteSpace(Host) || string.IsNullOrWhiteSpace(User))
        {
            throw new DeployException("The site file needs host and user.");
        }

        if (!Url.IsAbsoluteUri || (Url.Scheme != Uri.UriSchemeHttps && !(Url.Scheme == Uri.UriSchemeHttp && Url.IsLoopback)))
        {
            throw new DeployException("The site url must be an absolute https:// address.");
        }

        if (CertificateSha256 is not null && NormalizedFingerprint(CertificateSha256).Length != 64)
        {
            throw new DeployException("certificateSha256 must be the 64 hex digits of a SHA-256 fingerprint.");
        }

        return this;
    }

    public static string NormalizedFingerprint(string fingerprint) =>
        fingerprint.Replace(":", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
}
