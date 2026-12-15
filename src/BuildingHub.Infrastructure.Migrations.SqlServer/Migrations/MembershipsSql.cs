using BuildingHub.Infrastructure.Persistence;

namespace BuildingHub.Infrastructure.Migrations.SqlServer.Migrations;

/// <summary>Hand-written SQL of the Memberships migration (DBC-01; ADR 0021, step T.3a), the SQL Server forms of the
/// PostgreSQL migration's. Batches are separated by <c>GO</c>.</summary>
internal static class MembershipsSql
{
    /// <summary>Runs first. No data is converted before release 1.0: invitation codes are gone, and auditor
    /// assignments, which pointed to accounts, now point to the building's records.</summary>
    public const string RemoveObsoleteRows = """
        DELETE FROM "Access"."AccessCode" WHERE "Purpose" = 'Invitation';
        DELETE FROM "Access"."RoleAssignment" WHERE "TenantId" IS NOT NULL;
        """;

    /// <summary>Runs last: assignments of one role never overlap for one account on the platform or one record in a
    /// building.</summary>
    public static string Up => string.Join(
        "\nGO\n",
        $"""DROP TRIGGER "Access"."{SqlServerSafetyNets.RoleAssignmentNoOverlapTrigger}";""",
        SafetyNetsSql.Overlap("Access", "RoleAssignment", SqlServerSafetyNets.RoleAssignmentNoOverlapTrigger,
            "EX_RoleAssignment_NoOverlap", ["Role"], "FromDate", "ToDate", ["TenantId", "UserId", "PartyId"]));

    /// <summary>Runs first on the way down: building assignments cannot point to accounts again, so they go.</summary>
    public static string Down => string.Join(
        "\nGO\n",
        """DELETE FROM "Access"."RoleAssignment" WHERE "TenantId" IS NOT NULL;""",
        $"""DROP TRIGGER "Access"."{SqlServerSafetyNets.RoleAssignmentNoOverlapTrigger}";""",
        SafetyNetsSql.Overlap("Access", "RoleAssignment", SqlServerSafetyNets.RoleAssignmentNoOverlapTrigger,
            "EX_RoleAssignment_NoOverlap", ["UserId", "Role"], "FromDate", "ToDate", ["TenantId"]));
}
