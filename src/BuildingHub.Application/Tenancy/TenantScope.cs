using BuildingHub.Application.Common;

namespace BuildingHub.Application.Tenancy;

/// <summary>The per-request <see cref="ITenantContext"/>. The API enters the building named by the route after checking
/// the caller may use it; platform use cases enter the building they change, so their audit events join its chain.
/// Entered at most once, or visited in turn by a platform use case (<see cref="Visit"/>).</summary>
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

    /// <summary>For a platform use case that changes several buildings in one transaction (a merge of verified
    /// persons, a number move): works in <paramref name="tenantId"/> until the result is disposed, then returns to no
    /// building. Save before leaving: rows of a building are saved only while working in it, and audit events join
    /// the chain of the building in effect when they are saved (ADR 0021 point 10).</summary>
    public IDisposable Visit(long tenantId)
    {
        if (TenantId is not null)
        {
            throw new InvalidOperationException("A request that works in a building visits no other.");
        }

        TenantId = tenantId;
        return new Leave(this);
    }

    private sealed class Leave(TenantScope scope) : IDisposable
    {
        public void Dispose()
        {
            scope.TenantId = null;
            scope.Route = null;
        }
    }
}
