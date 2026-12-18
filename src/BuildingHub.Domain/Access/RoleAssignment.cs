using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;

namespace BuildingHub.Domain.Access;

/// <summary>An assigned role for a date range. Only the administrator (a platform role, assigned to an account) and
/// auditor (held in one building, assigned to one of its records) roles are assigned; the manager roles come from
/// management terms and handovers, owner and resident from tenures (R-0004 FR-5). An auditor assignment makes its
/// record an invitation, and the role reaches the account of the verified person who accepts it (ADR 0021 point 4;
/// owner's decision at the start of step T.3a). Assignments of one role to one account or record never overlap; the
/// database enforces it with an exclusion constraint.</summary>
public sealed class RoleAssignment : TrackedEntity
{
    private RoleAssignment()
    {
    }

    /// <summary>The building the role is held in; null for the platform role administrator (ADR 0020). Set by the
    /// persistence layer from the current building when a building role is added.</summary>
    public long? TenantId { get; private set; }

    /// <summary>The account holding the platform role; null for a building role.</summary>
    public long? UserId { get; private set; }

    /// <summary>The building's record holding the building role; null for the platform role.</summary>
    public long? PartyId { get; private set; }

    public Role Role { get; private set; }

    public DateOnly FromDate { get; private set; }

    /// <summary>Last day the role is held, inclusive; null while it lasts.</summary>
    public DateOnly? ToDate { get; private set; }

    /// <summary>Assigns the platform role administrator to an account. The manager role is refused without a field,
    /// since no input can make it valid: the manager changes only through a handover (R-0004 AC-4).</summary>
    public static Result<RoleAssignment> Create(long userId, Role role, DateOnly fromDate, DateOnly? toDate = null) =>
        Check(role, Role.Administrator, fromDate, toDate) is { } errors
            ? Result.Failure<RoleAssignment>(errors)
            : new RoleAssignment { UserId = userId, Role = role, FromDate = fromDate, ToDate = toDate };

    /// <summary>Assigns the building role auditor to one of the building's records.</summary>
    public static Result<RoleAssignment> ForParty(long partyId, Role role, DateOnly fromDate, DateOnly? toDate = null) =>
        Check(role, Role.Auditor, fromDate, toDate) is { } errors
            ? Result.Failure<RoleAssignment>(errors)
            : new RoleAssignment { PartyId = partyId, Role = role, FromDate = fromDate, ToDate = toDate };

    private static List<DomainError>? Check(Role role, Role allowed, DateOnly fromDate, DateOnly? toDate)
    {
        if (role == Role.Manager)
        {
            return [new DomainError(AccessErrors.UseHandover)];
        }

        if (role != allowed)
        {
            return [new DomainError(AccessErrors.RoleNotAssignable, "role")];
        }

        var errors = new List<DomainError>();
        DatedPeriod.Validate(fromDate, toDate, "toDate", errors);
        return errors.Count > 0 ? errors : null;
    }

    public bool IsActiveOn(DateOnly date) => DatedPeriod.Contains(FromDate, ToDate, date);

    public bool Overlaps(RoleAssignment other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return !ReferenceEquals(other, this) && (Id == 0 || other.Id != Id) && other.UserId == UserId && other.PartyId == PartyId && other.Role == Role
            && DatedPeriod.Overlaps(FromDate, ToDate, other.FromDate, other.ToDate);
    }

    /// <summary>Moves a building role to another record of the building, when the manager merges duplicates (ADR 0021
    /// point 9).</summary>
    public void MoveToParty(long partyId)
    {
        if (PartyId is null)
        {
            throw new InvalidOperationException("Only a building role belongs to a record.");
        }

        PartyId = partyId;
    }

    /// <summary>Moves a role held by an account to the surviving account of a merge of verified persons (ADR 0021
    /// point 9).</summary>
    public void MoveToUser(long userId)
    {
        if (UserId is null)
        {
            throw new InvalidOperationException("Only a role held by an account moves to another account.");
        }

        UserId = userId;
    }

    /// <summary>Ends the assignment on <paramref name="toDate"/>, the last day it is held.</summary>
    public IReadOnlyList<DomainError> End(DateOnly toDate)
    {
        var errors = new List<DomainError>();
        DatedPeriod.Validate(FromDate, toDate, "toDate", errors);
        if (errors.Count == 0)
        {
            ToDate = toDate;
        }

        return errors;
    }
}
