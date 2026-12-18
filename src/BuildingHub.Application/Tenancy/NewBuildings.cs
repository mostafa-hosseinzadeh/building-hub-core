using BuildingHub.Application.Access;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Building;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Platform;
using BuildingHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Tenancy;

/// <summary>
/// Buildings created on the site by users who verified their mobile in the platform bot, who become the building's
/// manager (R-0023 FR-2, AC-13; step T.3c). The administrator creates none. A user may create as many buildings as
/// their account's limit allows, or the platform's when the account has none (default 3; owner's decision at the start
/// of step T.3c); a building counts for the user who started its first management term.
/// </summary>
public sealed class NewBuildings(IAppDb db, IUserAccounts users, UserRoles roles, CreateBuilding create)
{
    public async Task<Result<long>> CreateAsync(long userId, BuildingSetup input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if ((await roles.GetPlatformAsync(userId, cancellationToken)).Contains(Role.Administrator))
        {
            return new DomainError(TenantErrors.AdministratorCreatesNone);
        }

        if (!await db.VerifiedPersons.AsNoTracking().AnyAsync(p => p.UserAccountId == userId && p.Mobile != null && p.MergedIntoId == null, cancellationToken))
        {
            return new DomainError(MembershipErrors.VerificationRequired);
        }

        var (created, limit) = await CountAsync(userId, cancellationToken);
        if (created >= limit)
        {
            return new DomainError(TenantErrors.BuildingLimit);
        }

        return await create.ExecuteAsync(userId, input, cancellationToken);
    }

    /// <summary>How many buildings the user created, and how many they may.</summary>
    public async Task<(int Created, int Limit)> CountAsync(long userId, CancellationToken cancellationToken)
    {
        var account = await users.FindAsync(userId, cancellationToken);
        var limit = account?.MaxBuildings
            ?? await db.PlatformSettings.AsNoTracking().Select(s => (int?)s.MaxBuildingsPerUser).SingleOrDefaultAsync(cancellationToken)
            ?? PlatformSettings.DefaultMaxBuildingsPerUser;
        var terms = db.ManagementTerms.IgnoreQueryFilters().AsNoTracking();
        var created = await terms
            .Where(t => t.UserId == userId)
            .CountAsync(t => !terms.Any(o => o.TenantId == t.TenantId && (o.StartedAt < t.StartedAt || (o.StartedAt == t.StartedAt && o.Id < t.Id))), cancellationToken);
        return (created, limit);
    }
}
