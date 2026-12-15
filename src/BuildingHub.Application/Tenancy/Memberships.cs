using BuildingHub.Application.Access;
using BuildingHub.Application.Common;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Tenancy;

/// <summary>What the invitation use cases share (ADR 0021 points 1 and 4): the roles a record gives, which make it an
/// invitation, and the membership of an account in the building of the request.</summary>
public sealed class Memberships(IAppDb db, IUserAccounts users, TimeProvider clock)
{
    /// <summary>The roles each record gives in its building: owner for a co-owner of any ownership, resident for the
    /// contact of any residency, past ones included (R-0004 FR-5), and auditor while an assignment has not ended.
    /// Read across buildings on purpose: the records are already chosen by the caller.</summary>
    public async Task<IReadOnlyDictionary<long, IReadOnlyList<Role>>> RolesOfAsync(IReadOnlyCollection<long> partyIds, CancellationToken cancellationToken)
    {
        var today = UserRoles.PlatformDate(clock.GetUtcNow());
        var owners = await db.Tenures.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.Kind == TenureKind.Ownership)
            .SelectMany(t => t.CoOwners)
            .Where(c => partyIds.Contains(c.PartyId))
            .Select(c => c.PartyId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var residents = await db.Tenures.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.Kind == TenureKind.Residency && t.ContactPartyId != null && partyIds.Contains(t.ContactPartyId.Value))
            .Select(t => t.ContactPartyId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);
        var assigned = await db.RoleAssignments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.PartyId != null && partyIds.Contains(a.PartyId.Value) && (a.ToDate == null || a.ToDate >= today))
            .Select(a => new { PartyId = a.PartyId!.Value, a.Role })
            .Distinct()
            .ToListAsync(cancellationToken);

        var roles = partyIds.ToDictionary(id => id, _ => new SortedSet<Role>());
        foreach (var id in owners)
        {
            roles[id].Add(Role.Owner);
        }

        foreach (var id in residents)
        {
            roles[id].Add(Role.Resident);
        }

        foreach (var a in assigned)
        {
            roles[a.PartyId].Add(a.Role);
        }

        return roles.Where(r => r.Value.Count > 0).ToDictionary(r => r.Key, r => (IReadOnlyList<Role>)[.. r.Value]);
    }

    /// <summary>The account's membership of the building of the request, or null.</summary>
    public Task<Membership?> FindAsync(long userId, CancellationToken cancellationToken) =>
        db.Memberships.SingleOrDefaultAsync(m => m.UserId == userId, cancellationToken);

    /// <summary>Sets the account's membership of the building of the request, creating it when there is none, and ends
    /// the account's sessions when access changes, so it takes effect at once (ADR 0021 point 11). True when the status
    /// changed.</summary>
    public async Task<bool> SetAsync(long userId, MembershipStatus status, CancellationToken cancellationToken)
    {
        var membership = await FindAsync(userId, cancellationToken);
        var wasActive = membership?.IsActive == true;
        if (membership is null)
        {
            db.Memberships.Add(Membership.Start(userId, status));
        }
        else if (!membership.MoveTo(status))
        {
            return false;
        }

        await db.SaveAsync(cancellationToken);
        if (wasActive || status == MembershipStatus.Active)
        {
            await users.InvalidateSessionsAsync(userId, cancellationToken);
        }

        return true;
    }
}
