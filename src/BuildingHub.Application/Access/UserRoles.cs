using BuildingHub.Application.Common;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Access;

/// <summary>The roles a user holds now: assigned roles active today, manager while a term is open, past manager after
/// a term ended, and owner or resident from the tenures of the person linked to the account (R-0004 FR-5). A tenure
/// gives its role from its first day on and keeps it after it ends, while the account is active, so people who moved
/// out still see their own period; the queries limit what they see to the tenure's dates.</summary>
public sealed class UserRoles(IAppDb db, TimeProvider clock)
{
    public async Task<IReadOnlyList<Role>> GetAsync(long userId, CancellationToken cancellationToken)
    {
        var building = await db.Buildings.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (building is null)
        {
            return [];
        }

        var today = building.DateOf(clock.GetUtcNow());
        var roles = new SortedSet<Role>(await db.RoleAssignments.AsNoTracking()
            .Where(a => a.UserId == userId && a.FromDate <= today && (a.ToDate == null || a.ToDate >= today))
            .Select(a => a.Role)
            .ToListAsync(cancellationToken));

        var terms = await db.ManagementTerms.AsNoTracking()
            .Where(t => t.UserId == userId)
            .Select(t => new { Open = t.EndedAt == null })
            .ToListAsync(cancellationToken);
        if (terms.Any(t => t.Open))
        {
            roles.Add(Role.Manager);
        }

        if (terms.Any(t => !t.Open))
        {
            roles.Add(Role.PastManager);
        }

        var people = db.Persons.AsNoTracking().Where(p => p.UserAccountId == userId).Select(p => p.Id);
        var started = db.Tenures.AsNoTracking().Where(t => t.FromDate <= today);
        if (await started.AnyAsync(t => t.Kind == TenureKind.Ownership && t.CoOwners.Any(c => people.Contains(c.PersonId)), cancellationToken))
        {
            roles.Add(Role.Owner);
        }

        if (await started.AnyAsync(t => t.Kind == TenureKind.Residency && t.ContactPersonId != null && people.Contains(t.ContactPersonId.Value), cancellationToken))
        {
            roles.Add(Role.Resident);
        }

        return [.. roles];
    }
}
