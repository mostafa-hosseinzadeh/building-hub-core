namespace BuildingHub.Deploy;

/// <summary>What a deployment changes on the site: the package compared with the site's manifest.</summary>
internal sealed record DeployPlan(
    string? CurrentVersion,
    string NewVersion,
    IReadOnlyList<string> Added,
    IReadOnlyList<string> Changed,
    IReadOnlyList<string> Removed,
    int Unchanged)
{
    public IEnumerable<string> Uploads => Added.Concat(Changed);

    public bool ChangesFiles => Added.Count + Changed.Count + Removed.Count > 0;

    /// <param name="package">The package to deploy.</param>
    /// <param name="current">The site's manifest; none on a first deployment.</param>
    /// <param name="all">Upload every file, also those the manifest says are unchanged.</param>
    public static DeployPlan Create(Package package, DeployManifest? current, bool all)
    {
        var known = current?.Files ?? new Dictionary<string, string>(SitePaths.Comparer);
        var added = new List<string>();
        var changed = new List<string>();
        var unchanged = 0;
        foreach (var file in package.Files.Values.OrderBy(f => f.Path, StringComparer.Ordinal))
        {
            if (!known.TryGetValue(file.Path, out var hash))
            {
                added.Add(file.Path);
            }
            else if (all || !string.Equals(hash, file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                changed.Add(file.Path);
            }
            else
            {
                unchanged++;
            }
        }

        var removed = known.Keys
            .Where(path => !package.Files.ContainsKey(path) && !SitePaths.IsProtected(path))
            .Order(StringComparer.Ordinal)
            .ToList();
        return new DeployPlan(current?.Version, package.Version, added, changed, removed, unchanged);
    }
}
