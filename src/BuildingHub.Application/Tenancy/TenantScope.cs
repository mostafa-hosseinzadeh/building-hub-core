using BuildingHub.Application.Common;

namespace BuildingHub.Application.Tenancy;

/// <summary>The per-request <see cref="ITenantContext"/>. The API enters the building named by the route after checking
/// the caller belongs to it; the setup wizard enters the building it has just created. Entered at most once.</summary>
public sealed class TenantScope : ITenantContext
{
    public long? TenantId { get; private set; }

    public string? Route { get; private set; }

    public void Enter(long tenantId, string route)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(route);
        if (TenantId is not null && TenantId != tenantId)
        {
            throw new InvalidOperationException("A request works in one building only.");
        }

        TenantId = tenantId;
        Route = route;
    }
}
