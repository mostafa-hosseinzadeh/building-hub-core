namespace BuildingHub.Application.Common;

/// <summary>The building the current request works in (ADR 0020), resolved once from the route; null outside a
/// building (sign-in, own account, platform administration). The database filters every building-owned table by it.</summary>
public interface ITenantContext
{
    long? TenantId { get; }

    /// <summary>The building's route, lower case; null outside a building, and in a building whose manager has not set
    /// its route yet (R-0023 FR-3).</summary>
    string? Route { get; }
}
