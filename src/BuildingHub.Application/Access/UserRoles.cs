using BuildingHub.Application.Common;
using BuildingHub.Domain.Access;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Access;

/// <summary>The roles a user holds now: assigned roles active today, manager while a term is open, past manager after
/// a term ended. Owner and resident roles from tenures arrive with the people feature (plan step 1.3).</summary>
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

        return [.. roles];
    }
}
