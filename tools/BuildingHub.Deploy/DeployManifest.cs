using System.Text.Json;

namespace BuildingHub.Deploy;

/// <summary>
/// What the tool last deployed, kept on the site in <see cref="SitePaths.Manifest"/>: the version and the SHA-256 of
/// every file it put there. Only files it lists are ever deleted.
/// </summary>
internal sealed record DeployManifest(string Version, DateTimeOffset DeployedAt, IReadOnlyDictionary<string, string> Files)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public static DeployManifest? Parse(byte[]? content)
    {
        if (content is null)
        {
            return null;
        }

        try
        {
            var manifest = JsonSerializer.Deserialize<DeployManifest>(content, Json)
                ?? throw new JsonException("empty");
            return manifest with { Files = new Dictionary<string, string>(manifest.Files, SitePaths.Comparer) };
        }
        catch (JsonException e)
        {
            throw new DeployException(
                $"The site's {SitePaths.Manifest} is damaged ({e.Message}). Delete it to deploy every file again.", e);
        }
    }

    public byte[] ToBytes() => JsonSerializer.SerializeToUtf8Bytes(this, Json);
}
