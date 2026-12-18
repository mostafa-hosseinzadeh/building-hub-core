namespace BuildingHub.Domain.Tenancy;

public static class TenantErrors
{
    /// <summary>The user created as many buildings as their limit allows (R-0023 FR-2; owner's decision at the start of
    /// step T.3c).</summary>
    public const string BuildingLimit = "tenancy.building_limit";

    /// <summary>The administrator does not create buildings (R-0023 FR-2).</summary>
    public const string AdministratorCreatesNone = "tenancy.administrator_creates_none";

    /// <summary>A route breaks the format rules of R-0023 FR-3.</summary>
    public const string RouteInvalid = "tenancy.route_invalid";

    /// <summary>A route is one of the words the system keeps for itself (R-0023 FR-3).</summary>
    public const string RouteReserved = "tenancy.route_reserved";

    /// <summary>Another building has the route, or it still redirects to another building (R-0023 FR-3, FR-4).</summary>
    public const string RouteTaken = "tenancy.route_taken";

    /// <summary>The building already has a route; only the administrator changes it (R-0023 AC-2).</summary>
    public const string RouteFixed = "tenancy.route_fixed";

    /// <summary>The new route is the building's current one.</summary>
    public const string RouteUnchanged = "tenancy.route_unchanged";

    /// <summary>The route whose redirect is to be removed is the building's current route, or no redirect of it.</summary>
    public const string RedirectNotFound = "tenancy.redirect_not_found";

    /// <summary>No building with this route that the user belongs to (R-0023 AC-4): the same answer whether the
    /// building exists or not.</summary>
    public const string BuildingNotFound = "tenancy.building_not_found";

    /// <summary>The administrator suspended the building; its members cannot enter it (R-0023 FR-10).</summary>
    public const string BuildingSuspended = "tenancy.building_suspended";

    /// <summary>The building is archived, or the user may only read it (R-0023 FR-5, FR-10, AC-12).</summary>
    public const string BuildingReadOnly = "tenancy.building_read_only";

    /// <summary>The building's status does not allow this change (suspending a building that is not active, and so on).</summary>
    public const string StatusChangeNotAllowed = "tenancy.status_change_not_allowed";
}
