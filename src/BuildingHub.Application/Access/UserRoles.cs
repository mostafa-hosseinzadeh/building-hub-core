using BuildingHub.Application.Common;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Access;

/// <summary>A building a user belongs to, for the building switcher (R-0023 FR-8).</summary>
public sealed record UserBuilding(long TenantId, string? Route, string Name, TenantStatus Status);

/// <summary>
/// The roles a user holds now (R-0004 FR-1, FR-5; ADR 0020, ADR 0021). The administrator is a platform role, held
/// without a building. In a building, and only with an active membership of it (owner's decision at the start of step
/// T.3a): manager while a term is open, past manager after a term ended, and, through the record linked to the
/// account's verified person, auditor while an assignment of that record is active and owner or resident from its
/// tenures. A tenure gives its role from its first day on and keeps it after it ends, while the account is active, so
/// people who moved out still see their own period; the queries limit what they see to the tenure's dates. A user
/// enters a building while they hold an active membership and any role in it.
/// </summary>
public sealed class UserRoles(IAppDb db, ITenantContext tenant, TimeProvider clock)
{
    /// <summary>The user's roles in the building of the request; none outside a building.</summary>
    public async Task<IReadOnlyList<Role>> GetAsync(long userId, CancellationToken cancellationToken)
    {
        if (tenant.TenantId is null)
        {
            return [];
        }

        var building = await db.Buildings.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (building is null)
        {
            return [];
        }

        if (!await db.Memberships.AsNoTracking().AnyAsync(m => m.UserId == userId && m.Status == MembershipStatus.Active, cancellationToken))
        {
            return [];
        }

        var today = building.DateOf(clock.GetUtcNow());
        var people = LinkedParties(db.Parties.AsNoTracking(), userId).Select(p => p.Id);
        var roles = new SortedSet<Role>(await db.RoleAssignments.AsNoTracking()
            .Where(a => a.TenantId != null && a.PartyId != null && people.Contains(a.PartyId.Value) && a.FromDate <= today && (a.ToDate == null || a.ToDate >= today))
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

        var started = db.Tenures.AsNoTracking().Where(t => t.FromDate <= today);
        if (await started.AnyAsync(t => t.Kind == TenureKind.Ownership && t.CoOwners.Any(c => people.Contains(c.PartyId)), cancellationToken))
        {
            roles.Add(Role.Owner);
        }

        if (await started.AnyAsync(t => t.Kind == TenureKind.Residency && t.ContactPartyId != null && people.Contains(t.ContactPartyId.Value), cancellationToken))
        {
            roles.Add(Role.Resident);
        }

        return [.. roles];
    }

    /// <summary>The user's platform roles: the administrator while an assignment is active.</summary>
    public async Task<IReadOnlyList<Role>> GetPlatformAsync(long userId, CancellationToken cancellationToken)
    {
        var today = PlatformToday();
        var administrator = await db.RoleAssignments.AsNoTracking()
            .AnyAsync(a => a.TenantId == null && a.UserId == userId && a.Role == Role.Administrator && a.FromDate <= today && (a.ToDate == null || a.ToDate >= today), cancellationToken);
        return administrator ? [Role.Administrator] : [];
    }

    /// <summary>True when the user must use TOTP (R-0003 FR-4): they hold the administrator role, or a manager or
    /// auditor role in any building.</summary>
    public async Task<bool> RequiresTotpAsync(long userId, CancellationToken cancellationToken)
    {
        if ((await GetPlatformAsync(userId, cancellationToken)).Any(RoleRules.RequiresTotp))
        {
            return true;
        }

        // Across buildings on purpose: a second factor protects the account in every building it reaches.
        var today = PlatformToday();
        var people = LinkedParties(db.Parties.IgnoreQueryFilters().AsNoTracking(), userId);
        return await db.ManagementTerms.IgnoreQueryFilters().AsNoTracking().AnyAsync(t => t.UserId == userId && t.EndedAt == null, cancellationToken)
            || await db.RoleAssignments.IgnoreQueryFilters().AsNoTracking().AnyAsync(
                a => a.Role == Role.Auditor && a.FromDate <= today && (a.ToDate == null || a.ToDate >= today)
                    && people.Any(p => p.TenantId == a.TenantId && p.Id == a.PartyId),
                cancellationToken);
    }

    /// <summary>The buildings the user is an active member of and holds a role in (R-0023 FR-8). Read across buildings
    /// on purpose: it lists only each building's route and name, to the user themself.</summary>
    public async Task<IReadOnlyList<UserBuilding>> GetBuildingsAsync(long userId, CancellationToken cancellationToken)
    {
        var today = PlatformToday();
        var managed = db.ManagementTerms.IgnoreQueryFilters().Where(t => t.UserId == userId).Select(t => t.TenantId);
        var people = LinkedParties(db.Parties.IgnoreQueryFilters(), userId);
        var assigned = db.RoleAssignments.IgnoreQueryFilters()
            .Where(a => a.TenantId != null && a.FromDate <= today && (a.ToDate == null || a.ToDate >= today)
                && people.Any(p => p.TenantId == a.TenantId && p.Id == a.PartyId))
            .Select(a => a.TenantId!.Value);
        var tenured = db.Tenures.IgnoreQueryFilters()
            .Where(t => t.FromDate <= today && (people.Any(p => p.TenantId == t.TenantId && p.Id == t.ContactPartyId)
                || t.CoOwners.Any(c => people.Any(p => p.TenantId == c.TenantId && p.Id == c.PartyId))))
            .Select(t => t.TenantId);
        var active = db.Memberships.IgnoreQueryFilters().Where(m => m.UserId == userId && m.Status == MembershipStatus.Active).Select(m => m.TenantId);
        var ids = managed.Union(assigned).Union(tenured).Intersect(active);
        return await (from t in db.Tenants.AsNoTracking()
                      join b in db.Buildings.IgnoreQueryFilters().AsNoTracking() on t.Id equals b.TenantId
                      where ids.Contains(t.Id)
                      orderby b.Name
                      select new UserBuilding(t.Id, t.Route, b.Name, t.Status)).ToListAsync(cancellationToken);
    }

    /// <summary>The records linked to the verified person who owns the account (ADR 0021 point 4).</summary>
    public IQueryable<BuildingParty> LinkedParties(IQueryable<BuildingParty> parties, long userId) =>
        parties.Where(p => p.PersonId != null && db.VerifiedPersons.Any(v => v.Id == p.PersonId && v.UserAccountId == userId));

    /// <summary>The date of <paramref name="now"/> outside any building, in the default time zone of buildings, for
    /// platform roles.</summary>
    public static DateOnly PlatformDate(DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(Building.DefaultTimeZone)).DateTime);

    private DateOnly PlatformToday() => PlatformDate(clock.GetUtcNow());
}
