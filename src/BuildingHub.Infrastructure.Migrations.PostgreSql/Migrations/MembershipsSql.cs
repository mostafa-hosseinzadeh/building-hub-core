namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations;

/// <summary>Hand-written SQL of the Memberships migration (DBC-01; ADR 0021, step T.3a).</summary>
internal static class MembershipsSql
{
    /// <summary>Runs first. No data is converted before release 1.0 (owner's decision, 2026-12-14): invitation codes
    /// are gone, and auditor assignments, which pointed to accounts, now point to the building's records, so the old
    /// ones are removed rather than moved.</summary>
    public const string RemoveObsoleteRows = """
        DELETE FROM "Access"."AccessCode" WHERE "Purpose" = 'Invitation';
        DELETE FROM "Access"."RoleAssignment" WHERE "TenantId" IS NOT NULL;
        """;

    /// <summary>Runs last: assignments of one role never overlap for one account on the platform or one record in a
    /// building (R-0004 FR-3).</summary>
    public const string Up = """
        ALTER TABLE "Access"."RoleAssignment" DROP CONSTRAINT "EX_RoleAssignment_NoOverlap";
        ALTER TABLE "Access"."RoleAssignment" ADD CONSTRAINT "EX_RoleAssignment_NoOverlap"
            EXCLUDE USING gist (
                coalesce("TenantId", 0) WITH =,
                coalesce("UserId", 0) WITH =,
                coalesce("PartyId", 0) WITH =,
                "Role" WITH =,
                daterange("FromDate", "ToDate", '[]') WITH &&);
        """;

    /// <summary>Runs first on the way down: building assignments cannot point to accounts again, so they go.</summary>
    public const string Down = """
        DELETE FROM "Access"."RoleAssignment" WHERE "TenantId" IS NOT NULL;
        ALTER TABLE "Access"."RoleAssignment" DROP CONSTRAINT "EX_RoleAssignment_NoOverlap";
        ALTER TABLE "Access"."RoleAssignment" ADD CONSTRAINT "EX_RoleAssignment_NoOverlap"
            EXCLUDE USING gist (
                coalesce("TenantId", 0) WITH =,
                "UserId" WITH =,
                "Role" WITH =,
                daterange("FromDate", "ToDate", '[]') WITH &&);
        """;
}
