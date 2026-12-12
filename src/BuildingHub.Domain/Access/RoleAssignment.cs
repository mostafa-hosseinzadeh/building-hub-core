using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Access;

/// <summary>An assigned role for a date range. Only the administrator and auditor roles are assigned; the manager roles
/// come from management terms and handovers, owner and resident from tenures (R-0004 FR-5).</summary>
public sealed class RoleAssignment : TrackedEntity
{
    private RoleAssignment()
    {
    }

    public long UserId { get; private set; }

    public Role Role { get; private set; }

    public DateOnly FromDate { get; private set; }

    /// <summary>Last day the role is held, inclusive; null while it lasts.</summary>
    public DateOnly? ToDate { get; private set; }

    public static Result<RoleAssignment> Create(long userId, Role role, DateOnly fromDate) => role switch
    {
        Role.Administrator or Role.Auditor => new RoleAssignment { UserId = userId, Role = role, FromDate = fromDate },
        Role.Manager => new DomainError(AccessErrors.UseHandover, "role"),
        _ => new DomainError(AccessErrors.RoleNotAssignable, "role"),
    };

    public bool IsActiveOn(DateOnly date) => FromDate <= date && (ToDate is null || date <= ToDate);
}
