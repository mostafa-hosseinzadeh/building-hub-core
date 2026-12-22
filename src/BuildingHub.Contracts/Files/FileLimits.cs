namespace BuildingHub.Contracts.Files;

/// <summary>Sizes of stored files, in bytes (R-0017 FR-1).</summary>
public static class FileLimits
{
    /// <summary>The largest file of a building without a limit of its own, and of records outside a building.</summary>
    public const long DefaultMaxSize = 512 * 1024;
}
