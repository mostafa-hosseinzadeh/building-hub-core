namespace BuildingHub.Domain.Access;

/// <summary>The roles of R-0004; one user may hold several.</summary>
public enum Role
{
    Administrator,
    Manager,
    IncomingManager,
    PastManager,
    Auditor,
    Owner,
    Resident,
}

public static class RoleRules
{
    /// <summary>Roles that must use a TOTP second factor (R-0003 FR-4).</summary>
    public static bool RequiresTotp(Role role) =>
        role is Role.Administrator or Role.Manager or Role.IncomingManager or Role.Auditor;
}
