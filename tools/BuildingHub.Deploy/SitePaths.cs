namespace BuildingHub.Deploy;

/// <summary>Paths on the site, relative to its root, with forward slashes. IIS paths ignore case.</summary>
internal static class SitePaths
{
    public const string Offline = "app_offline.htm";
    public const string Manifest = "App_Data/deploy/manifest.json";
    public const string Settings = "appsettings.Production.json";

    /// <summary>Suffix of a file being uploaded; it replaces the real one only behind <see cref="Offline"/>.</summary>
    public const string UploadSuffix = ".deploying";

    public static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;

    /// <summary>
    /// Paths the tool never writes from a package and never deletes: the site's data and logs, its settings and the
    /// offline page (R-0022 FR-9). The manifest under <c>App_Data</c> is the tool's own and written separately.
    /// </summary>
    public static bool IsProtected(string path) =>
        path.Equals("App_Data", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("App_Data/", StringComparison.OrdinalIgnoreCase)
        || path.Equals(Settings, StringComparison.OrdinalIgnoreCase)
        || path.Equals(Offline, StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(UploadSuffix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Normalizes a zip entry name; refuses names that leave the site root.</summary>
    public static string Normalize(string entryName)
    {
        var path = entryName.Replace('\\', '/');
        if (path.StartsWith('/') || path.Contains(':', StringComparison.Ordinal)
            || path.Split('/').Any(part => part is ".." or "."))
        {
            throw new DeployException($"The package holds a file outside the site root: {entryName}");
        }

        return path;
    }
}
