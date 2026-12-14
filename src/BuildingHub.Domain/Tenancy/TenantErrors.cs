namespace BuildingHub.Domain.Tenancy;

public static class TenantErrors
{
    /// <summary>A route breaks the format rules of R-0023 FR-3.</summary>
    public const string RouteInvalid = "tenancy.route_invalid";

    /// <summary>A route is one of the words the system keeps for itself (R-0023 FR-3).</summary>
    public const string RouteReserved = "tenancy.route_reserved";

    /// <summary>Another building has the route (R-0023 FR-3).</summary>
    public const string RouteTaken = "tenancy.route_taken";

    /// <summary>No building with this route that the user belongs to (R-0023 AC-4): the same answer whether the
    /// building exists or not.</summary>
    public const string BuildingNotFound = "tenancy.building_not_found";
}
