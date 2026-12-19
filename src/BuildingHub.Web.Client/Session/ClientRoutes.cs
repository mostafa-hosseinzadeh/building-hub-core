namespace BuildingHub.Web.Client.Session;

/// <summary>
/// The first segments of the pages outside any building. Every other first segment is a building's route (ADR 0020);
/// the server reserves these words so no building takes one (<c>Tenant.ReservedRoutes</c>).
/// </summary>
public static class ClientRoutes
{
    private static readonly HashSet<string> Global = new(StringComparer.OrdinalIgnoreCase)
    {
        "", "login", "setup", "account", "users", "forgot-password", "reset-password", "redeem-code", "link", "platform",
    };

    /// <summary>The first segment of a base-relative address, without query or fragment.</summary>
    public static string FirstSegment(string relativeAddress)
    {
        ArgumentNullException.ThrowIfNull(relativeAddress);
        return relativeAddress.Split('?', '#')[0].Split('/')[0];
    }

    public static bool IsGlobal(string firstSegment) => Global.Contains(firstSegment);
}
