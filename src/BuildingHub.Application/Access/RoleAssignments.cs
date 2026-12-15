using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Access;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;
using Role = BuildingHub.Domain.Access.Role;

namespace BuildingHub.Application.Access;

/// <summary>
/// Role assignments (R-0004 FR-1, FR-3; ADR 0020, ADR 0021): administrators on the platform, to accounts, by an
/// administrator; and auditors in a building, to the building's records, by its manager (owner's decision at the start
/// of step T.3a). An auditor assignment makes a Real record with a mobile an invitation, and the role reaches the
/// account of whoever accepts it. Each place accepts only its own role, and lists and ends only its own assignments.
/// The manager changes only through a handover (AC-4); owner and resident come from tenures. A change ends the
/// affected account's open sessions at their next check, so new roles apply within a minute (docs/security/README.md).
/// There is always an administrator: the last open administrator assignment cannot be ended.
/// </summary>
public sealed class RoleAssignments(IAppDb db, IUserAccounts users, AuditLog audit, ITenantContext tenant)
{
    /// <summary>The database constraint that keeps assignments of one role to one account or record from overlapping.</summary>
    public const string OverlapConstraint = "EX_RoleAssignment_NoOverlap";

    /// <summary>The platform's assignments, or, in a building, the building's; optionally of one account or record.</summary>
    public async Task<IReadOnlyList<RoleAssignmentItem>> ListAsync(long? userId, long? partyId, CancellationToken cancellationToken)
    {
        var query = Here(db.RoleAssignments.AsNoTracking());
        if (userId is not null)
        {
            query = query.Where(a => a.UserId == userId);
        }

        if (partyId is not null)
        {
            query = query.Where(a => a.PartyId == partyId);
        }

        var assignments = await query.OrderBy(a => a.UserId).ThenBy(a => a.PartyId).ThenBy(a => a.Role).ThenBy(a => a.FromDate).ToListAsync(cancellationToken);
        return [.. assignments.Select(ToItem)];
    }

    /// <summary>Assigns the administrator role to an account (outside any building).</summary>
    public async Task<Result<RoleAssignmentItem>> AssignAsync(AssignRoleRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var role = Enum.Parse<Role>(input.Role.ToString());
        var check = RoleAssignment.Create(input.UserId, role, input.FromDate, input.ToDate);
        if (!check.IsSuccess)
        {
            return Result.Failure<RoleAssignmentItem>(check.Errors);
        }

        if (tenant.TenantId is not null)
        {
            return new DomainError(AccessErrors.RoleNotAssignable, "role");
        }

        if (await users.FindAsync(input.UserId, cancellationToken) is null)
        {
            return new DomainError(PeopleErrors.UnknownReference, "userId");
        }

        return await AddAsync(() => RoleAssignment.Create(input.UserId, role, input.FromDate, input.ToDate).Value, cancellationToken);
    }

    /// <summary>Assigns the auditor role to a Real record of the building.</summary>
    public async Task<Result<RoleAssignmentItem>> AssignInBuildingAsync(AssignBuildingRoleRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var role = Enum.Parse<Role>(input.Role.ToString());
        var check = RoleAssignment.ForParty(input.PartyId, role, input.FromDate, input.ToDate);
        if (!check.IsSuccess)
        {
            return Result.Failure<RoleAssignmentItem>(check.Errors);
        }

        if (tenant.TenantId is null)
        {
            return new DomainError(AccessErrors.RoleNotAssignable, "role");
        }

        if (!await db.Parties.AnyAsync(p => p.Id == input.PartyId && p.Kind == PartyKind.Real, cancellationToken))
        {
            return new DomainError(PeopleErrors.UnknownReference, "partyId");
        }

        return await AddAsync(() => RoleAssignment.ForParty(input.PartyId, role, input.FromDate, input.ToDate).Value, cancellationToken);
    }

    public Task<Result<RoleAssignmentItem>> EndAsync(long id, EndRoleAssignmentRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return OverlapSafeAsync<RoleAssignmentItem>(
            async token =>
            {
                var assignment = await Here(db.RoleAssignments).SingleOrDefaultAsync(a => a.Id == id, token);
                if (assignment is null)
                {
                    return new DomainError(Contracts.Errors.ErrorCodes.NotFound);
                }

                var errors = assignment.End(input.ToDate);
                if (errors.Count > 0)
                {
                    return Result.Failure<RoleAssignmentItem>(errors);
                }

                if (assignment.Role == Role.Administrator
                    && !await db.RoleAssignments.AnyAsync(a => a.Id != id && a.TenantId == null && a.Role == Role.Administrator && a.ToDate == null, token))
                {
                    return new DomainError(AccessErrors.LastAdministrator);
                }

                await db.SaveAsync(token);
                audit.Record("access.role_assignment_ended", nameof(RoleAssignment), assignment.Id, new
                {
                    assignment.UserId,
                    assignment.PartyId,
                    Role = assignment.Role.ToString(),
                    assignment.ToDate,
                });
                await db.SaveAsync(token);
                await InvalidateHolderAsync(assignment, token);
                return ToItem(assignment);
            },
            cancellationToken);
    }

    private Task<Result<RoleAssignmentItem>> AddAsync(Func<RoleAssignment> create, CancellationToken cancellationToken) =>
        OverlapSafeAsync<RoleAssignmentItem>(
            async token =>
            {
                var assignment = create();
                if (await OverlapsAsync(assignment, token))
                {
                    return new DomainError(AccessErrors.RoleAlreadyAssigned);
                }

                db.RoleAssignments.Add(assignment);
                await db.SaveAsync(token);
                audit.Record("access.role_assigned", nameof(RoleAssignment), assignment.Id, new
                {
                    assignment.UserId,
                    assignment.PartyId,
                    Role = assignment.Role.ToString(),
                    assignment.FromDate,
                    assignment.ToDate,
                });
                await db.SaveAsync(token);
                await InvalidateHolderAsync(assignment, token);
                return ToItem(assignment);
            },
            cancellationToken);

    /// <summary>Ends the sessions of the account that holds the role: the assigned account, or the account of the
    /// verified person linked to the assigned record, if any.</summary>
    private async Task InvalidateHolderAsync(RoleAssignment assignment, CancellationToken token)
    {
        var userId = assignment.UserId ?? await db.Parties.AsNoTracking()
            .Where(p => p.Id == assignment.PartyId && p.PersonId != null)
            .Join(db.VerifiedPersons.AsNoTracking(), p => p.PersonId, v => v.Id, (p, v) => v.UserAccountId)
            .SingleOrDefaultAsync(token);
        if (userId is { } id)
        {
            await users.InvalidateSessionsAsync(id, token);
        }
    }

    /// <summary>The assignments of the place the request is in: the building's, or the platform's outside a building.</summary>
    private IQueryable<RoleAssignment> Here(IQueryable<RoleAssignment> assignments) =>
        tenant.TenantId is null ? assignments.Where(a => a.TenantId == null) : assignments.Where(a => a.TenantId != null);

    private static RoleAssignmentItem ToItem(RoleAssignment a) =>
        new(a.Id, a.UserId, a.PartyId, Enum.Parse<Contracts.Access.Role>(a.Role.ToString()), a.FromDate, a.ToDate);

    private async Task<bool> OverlapsAsync(RoleAssignment assignment, CancellationToken cancellationToken)
    {
        var others = await Here(db.RoleAssignments.AsNoTracking())
            .Where(a => a.UserId == assignment.UserId && a.PartyId == assignment.PartyId && a.Role == assignment.Role)
            .ToListAsync(cancellationToken);
        return others.Any(assignment.Overlaps);
    }

    private async Task<Result<T>> OverlapSafeAsync<T>(Func<CancellationToken, Task<Result<T>>> work, CancellationToken cancellationToken)
    {
        try
        {
            return await db.InTransactionAsync(work, cancellationToken);
        }
        catch (DbUpdateException e) when (db.IsOverlapViolation(e, OverlapConstraint))
        {
            return new DomainError(AccessErrors.RoleAlreadyAssigned);
        }
    }
}
