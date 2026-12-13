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
/// Administrator and auditor assignments, made by an administrator (R-0004 FR-1, FR-3). The manager changes only
/// through a handover (AC-4); owner and resident come from tenures. A change ends the user's open sessions at their
/// next check, so new roles apply within a minute (docs/security/README.md). There is always an administrator: the
/// last open administrator assignment cannot be ended.
/// </summary>
public sealed class RoleAssignments(IAppDb db, IUserAccounts users, AuditLog audit)
{
    /// <summary>The database constraint that keeps assignments of one role to one user from overlapping.</summary>
    public const string OverlapConstraint = "EX_RoleAssignment_NoOverlap";

    public async Task<IReadOnlyList<RoleAssignmentItem>> ListAsync(long? userId, CancellationToken cancellationToken)
    {
        var query = db.RoleAssignments.AsNoTracking();
        if (userId is not null)
        {
            query = query.Where(a => a.UserId == userId);
        }

        var assignments = await query.OrderBy(a => a.UserId).ThenBy(a => a.Role).ThenBy(a => a.FromDate).ToListAsync(cancellationToken);
        return [.. assignments.Select(ToItem)];
    }

    public async Task<Result<RoleAssignmentItem>> AssignAsync(AssignRoleRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var role = Enum.Parse<Role>(input.Role.ToString());
        var check = RoleAssignment.Create(input.UserId, role, input.FromDate, input.ToDate);
        if (!check.IsSuccess)
        {
            return Result.Failure<RoleAssignmentItem>(check.Errors);
        }

        if (await users.FindAsync(input.UserId, cancellationToken) is null)
        {
            return new DomainError(PeopleErrors.UnknownReference, "userId");
        }

        return await OverlapSafeAsync<RoleAssignmentItem>(
            async token =>
            {
                var assignment = RoleAssignment.Create(input.UserId, role, input.FromDate, input.ToDate).Value;
                if (await OverlapsAsync(assignment, token))
                {
                    return new DomainError(AccessErrors.RoleAlreadyAssigned);
                }

                db.RoleAssignments.Add(assignment);
                await db.SaveAsync(token);
                audit.Record("access.role_assigned", nameof(RoleAssignment), assignment.Id, new
                {
                    assignment.UserId,
                    Role = assignment.Role.ToString(),
                    assignment.FromDate,
                    assignment.ToDate,
                });
                await users.InvalidateSessionsAsync(assignment.UserId, token);
                return ToItem(assignment);
            },
            cancellationToken);
    }

    public Task<Result<RoleAssignmentItem>> EndAsync(long id, EndRoleAssignmentRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return OverlapSafeAsync<RoleAssignmentItem>(
            async token =>
            {
                var assignment = await db.RoleAssignments.SingleOrDefaultAsync(a => a.Id == id, token);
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
                    && !await db.RoleAssignments.AnyAsync(a => a.Id != id && a.Role == Role.Administrator && a.ToDate == null, token))
                {
                    return new DomainError(AccessErrors.LastAdministrator);
                }

                await db.SaveAsync(token);
                audit.Record("access.role_assignment_ended", nameof(RoleAssignment), assignment.Id, new
                {
                    assignment.UserId,
                    Role = assignment.Role.ToString(),
                    assignment.ToDate,
                });
                await users.InvalidateSessionsAsync(assignment.UserId, token);
                return ToItem(assignment);
            },
            cancellationToken);
    }

    private static RoleAssignmentItem ToItem(RoleAssignment a) =>
        new(a.Id, a.UserId, Enum.Parse<Contracts.Access.Role>(a.Role.ToString()), a.FromDate, a.ToDate);

    private async Task<bool> OverlapsAsync(RoleAssignment assignment, CancellationToken cancellationToken)
    {
        var others = await db.RoleAssignments.AsNoTracking()
            .Where(a => a.UserId == assignment.UserId && a.Role == assignment.Role)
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
