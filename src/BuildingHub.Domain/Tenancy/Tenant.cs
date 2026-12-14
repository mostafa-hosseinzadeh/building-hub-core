using System.Text.RegularExpressions;
using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Tenancy;

/// <summary>Where a building is in its life (R-0023 FR-9, FR-10). Trial and subscription states join in step T.5.</summary>
public enum TenantStatus
{
    Active,
    Suspended,
    Archived,
}

/// <summary>
/// One building of the installation, as the platform sees it (ADR 0020): its route and status. The building's own
/// data, its settings included, lives in tables that carry this tenant's id. Central: has no tenant itself.
/// </summary>
public sealed partial class Tenant : TrackedEntity
{
    public const int RouteMinLength = 3;
    public const int RouteMaxLength = 40;

    /// <summary>Words the client and the API use themselves, so no building may take them (R-0023 FR-3): the API and
    /// health paths, the folders of the client's files, the client's pages outside any building (its
    /// <c>ClientRoutes</c>) and a few kept for later.</summary>
    public static readonly IReadOnlySet<string> ReservedRoutes = new HashSet<string>(StringComparer.Ordinal)
    {
        "api", "health", "css", "fonts", "js", "assets",
        "setup", "login", "account", "users", "forgot-password", "reset-password", "redeem-code",
        "admin", "buildings", "platform", "help", "docs", "verify",
    };

    private Tenant()
    {
        Route = "";
    }

    /// <summary>Lower case; unique across buildings (R-0023 FR-3).</summary>
    public string Route { get; private set; }

    public TenantStatus Status { get; private set; }

    public static Result<Tenant> Create(string? route)
    {
        var checkedRoute = NormalizeRoute(route, "route");
        return checkedRoute.IsSuccess ? new Tenant { Route = checkedRoute.Value, Status = TenantStatus.Active } : Result.Failure<Tenant>(checkedRoute.Errors);
    }

    /// <summary>Checks a route against R-0023 FR-3 and returns it in lower case: 3 to 40 Latin lower-case letters,
    /// digits and hyphens, starting with a letter, and not a reserved word. Upper-case letters are accepted and lowered,
    /// since uniqueness ignores case.</summary>
    public static Result<string> NormalizeRoute(string? route, string field)
    {
        var text = route?.Trim().ToLowerInvariant() ?? "";
        if (text.Length == 0)
        {
            return new DomainError(TextRules.Required, field);
        }

        if (text.Length is < RouteMinLength or > RouteMaxLength || !RouteFormat().IsMatch(text))
        {
            return new DomainError(TenantErrors.RouteInvalid, field);
        }

        return ReservedRoutes.Contains(text) ? new DomainError(TenantErrors.RouteReserved, field) : text;
    }

    [GeneratedRegex("^[a-z][a-z0-9-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex RouteFormat();
}
