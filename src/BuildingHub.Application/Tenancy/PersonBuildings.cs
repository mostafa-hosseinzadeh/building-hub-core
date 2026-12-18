using BuildingHub.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Tenancy;

/// <summary>The buildings a verified person and their account belong to, read across buildings for a platform use case
/// whose audit events go to each of their chains (ADR 0021 point 10): records linked to the person or waiting for their
/// confirmation, the account's memberships, management terms and role assignments.</summary>
public static class PersonBuildings
{
    public static async Task<IReadOnlyList<long>> OfAsync(IAppDb db, long? personId, long? userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var parties = db.Parties.IgnoreQueryFilters()
            .Where(p => personId != null && (p.PersonId == personId || p.PendingPersonId == personId))
            .Select(p => p.TenantId);
        var memberships = db.Memberships.IgnoreQueryFilters().Where(m => userId != null && m.UserId == userId).Select(m => m.TenantId);
        var terms = db.ManagementTerms.IgnoreQueryFilters().Where(t => userId != null && t.UserId == userId).Select(t => t.TenantId);
        var roles = db.RoleAssignments.IgnoreQueryFilters().Where(r => userId != null && r.UserId == userId && r.TenantId != null).Select(r => r.TenantId!.Value);
        var all = await parties.Union(memberships).Union(terms).Union(roles).ToListAsync(cancellationToken);
        return [.. all.Distinct().Order()];
    }
}
