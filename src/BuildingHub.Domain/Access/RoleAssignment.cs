using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;

namespace BuildingHub.Domain.Access;

/// <summary>An assigned role for a date range. Only the administrator (a platform role) and auditor (held in one
/// building) roles are assigned; the manager roles
/// come from management terms and handovers, owner and resident from tenures (R-0004 FR-5). Assignments of one role
/// to one user never overlap; the database enforces it with an exclusion constraint.</summary>
public sealed class RoleAssignment : TrackedEntity
{
    private RoleAssignment()
    {
    }

    /// <summary>The building the role is held in; null for the platform role administrator (ADR 0020). Set by the
    /// persistence layer from the current building when a building role is added.</summary>
    public long? TenantId { get; private set; }

    public long UserId { get; private set; }

    public Role Role { get; private set; }

    public DateOnly FromDate { get; private set; }

    /// <summary>Last day the role is held, inclusive; null while it lasts.</summary>
    public DateOnly? ToDate { get; private set; }

    /// <summary>Assigns <paramref name="role"/>. The manager role is refused without a field, since no input can make
    /// it valid: the manager changes only through a handover (R-0004 AC-4).</summary>
    public static Result<RoleAssignment> Create(long userId, Role role, DateOnly fromDate, DateOnly? toDate = null)
    {
        switch (role)
        {
            case Role.Administrator or Role.Auditor:
                break;
            case Role.Manager:
                return new DomainError(AccessErrors.UseHandover);
            default:
                return new DomainError(AccessErrors.RoleNotAssignable, "role");
        }

        var errors = new List<DomainError>();
        DatedPeriod.Validate(fromDate, toDate, "toDate", errors);
        return errors.Count > 0
            ? Result.Failure<RoleAssignment>(errors)
            : new RoleAssignment { UserId = userId, Role = role, FromDate = fromDate, ToDate = toDate };
    }

    public bool IsActiveOn(DateOnly date) => DatedPeriod.Contains(FromDate, ToDate, date);

    public bool Overlaps(RoleAssignment other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return !ReferenceEquals(other, this) && (Id == 0 || other.Id != Id) && other.UserId == UserId && other.Role == Role
            && DatedPeriod.Overlaps(FromDate, ToDate, other.FromDate, other.ToDate);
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
