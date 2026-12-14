using BuildingHub.Application.Common;

namespace BuildingHub.Application.Tenancy;

/// <summary>The per-request <see cref="ITenantContext"/>. The API enters the building named by the route after checking
/// the caller may use it; platform use cases enter the building they change, so their audit events join its chain.
/// Entered at most once.</summary>
public sealed class TenantScope : ITenantContext
{
    public long? TenantId { get; private set; }

    public string? Route { get; private set; }

    public void Enter(long tenantId, string? route)
    {
        if (TenantId is not null && TenantId != tenantId)
        {
            throw new InvalidOperationException("A request works in one building only.");
        }

        TenantId = tenantId;
        Route = route;
    }
}
