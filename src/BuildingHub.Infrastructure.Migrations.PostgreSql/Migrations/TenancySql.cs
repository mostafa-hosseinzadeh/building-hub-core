namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations;

/// <summary>Hand-written SQL of the Tenancy migration (DBC-01; ADR 0020).</summary>
internal static class TenancySql
{
    /// <summary>The route the building of an existing installation gets; its manager can change it later.</summary>
    public const string FirstRoute = "building-1";

    /// <summary>Runs first: the single-building and single-open-term indexes on a constant give way to the per-building
    /// indexes of the model, which keep their names.</summary>
    public const string DropSingleIndexes = """
        DROP INDEX "Access"."IX_ManagementTerm_Open";
        DROP INDEX "Building"."IX_Building_Single";
        """;

    /// <summary>Runs once the tenant table exists and before the keys to it: the building of an existing installation
    /// becomes the first tenant, and every row of it is stamped. Administrator assignments stay on the platform;
    /// earlier audit events stay in the platform chain, so their hashes still verify.</summary>
    public const string FirstTenant = $$"""
        INSERT INTO "Tenancy"."Tenant" ("Route", "Status", "CreatedAt")
        SELECT '{{FirstRoute}}', 'Active', now() WHERE EXISTS (SELECT 1 FROM "Building"."Building");

        UPDATE "Building"."Building" SET "TenantId" = (SELECT "Id" FROM "Tenancy"."Tenant");
        UPDATE "Building"."Apartment" SET "TenantId" = (SELECT "Id" FROM "Tenancy"."Tenant");
        UPDATE "Building"."ApartmentAttributeValue" SET "TenantId" = (SELECT "Id" FROM "Tenancy"."Tenant");
        UPDATE "People"."Person" SET "TenantId" = (SELECT "Id" FROM "Tenancy"."Tenant");
        UPDATE "People"."Tenure" SET "TenantId" = (SELECT "Id" FROM "Tenancy"."Tenant");
        UPDATE "People"."CoOwner" SET "TenantId" = (SELECT "Id" FROM "Tenancy"."Tenant");
        UPDATE "People"."Headcount" SET "TenantId" = (SELECT "Id" FROM "Tenancy"."Tenant");
        UPDATE "People"."VacancyPeriod" SET "TenantId" = (SELECT "Id" FROM "Tenancy"."Tenant");
        UPDATE "Access"."ManagementTerm" SET "TenantId" = (SELECT "Id" FROM "Tenancy"."Tenant");
        UPDATE "Access"."RoleAssignment" SET "TenantId" = (SELECT "Id" FROM "Tenancy"."Tenant") WHERE "Role" <> 'Administrator';
        """;

    public const string Up = """
        -- A user's assignments of one role never overlap within one building, or on the platform (R-0004 FR-3).
        -- The other exclusion constraints need no tenant: their keys are rows of one building already.
        ALTER TABLE "Access"."RoleAssignment" DROP CONSTRAINT "EX_RoleAssignment_NoOverlap";
        ALTER TABLE "Access"."RoleAssignment" ADD CONSTRAINT "EX_RoleAssignment_NoOverlap"
            EXCLUDE USING gist (
                coalesce("TenantId", 0) WITH =,
                "UserId" WITH =,
                "Role" WITH =,
                daterange("FromDate", "ToDate", '[]') WITH &&);

        -- One hash chain per building and one for the platform (ADR 0020). The tenant is not hashed, so a building
        -- restored into another installation still verifies (ADR 0022). Keep the formula identical to
        -- AuditEvent.ComputeHash.
        CREATE OR REPLACE FUNCTION "Audit"."ChainAuditEvent"() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            previous text;
        BEGIN
            IF NEW."TenantId" IS NULL THEN
                PERFORM pg_advisory_xact_lock(hashtext('Audit.AuditEvent chain'));
                NEW."Id" := nextval(pg_get_serial_sequence('"Audit"."AuditEvent"', 'Id'));
                SELECT "Hash" INTO previous FROM "Audit"."AuditEvent" WHERE "TenantId" IS NULL ORDER BY "Id" DESC LIMIT 1;
            ELSE
                PERFORM pg_advisory_xact_lock(hashtext('Audit.AuditEvent chain ' || NEW."TenantId"::text));
                NEW."Id" := nextval(pg_get_serial_sequence('"Audit"."AuditEvent"', 'Id'));
                SELECT "Hash" INTO previous FROM "Audit"."AuditEvent" WHERE "TenantId" = NEW."TenantId" ORDER BY "Id" DESC LIMIT 1;
            END IF;
            NEW."PreviousHash" := previous;
            NEW."Hash" := encode(sha256(convert_to(concat_ws(chr(31),
                coalesce(previous, ''),
                to_char(NEW."OccurredAt" AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),
                coalesce(NEW."UserId"::text, ''),
                coalesce(NEW."ActingRole", ''),
                NEW."Channel",
                NEW."Action",
                NEW."EntityType",
                coalesce(NEW."EntityId", ''),
                coalesce(NEW."Changes"::text, ''),
                NEW."CorrelationId"), 'UTF8')), 'hex');
            RETURN NEW;
        END
        $$;
        """;

    /// <summary>Runs first on the way down. Going down keeps one building only: it fails when there are more.</summary>
    public const string Down = """
        CREATE OR REPLACE FUNCTION "Audit"."ChainAuditEvent"() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            previous text;
        BEGIN
            PERFORM pg_advisory_xact_lock(hashtext('Audit.AuditEvent chain'));
            NEW."Id" := nextval(pg_get_serial_sequence('"Audit"."AuditEvent"', 'Id'));
            SELECT "Hash" INTO previous FROM "Audit"."AuditEvent" ORDER BY "Id" DESC LIMIT 1;
            NEW."PreviousHash" := previous;
            NEW."Hash" := encode(sha256(convert_to(concat_ws(chr(31),
                coalesce(previous, ''),
                to_char(NEW."OccurredAt" AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),
                coalesce(NEW."UserId"::text, ''),
                coalesce(NEW."ActingRole", ''),
                NEW."Channel",
                NEW."Action",
                NEW."EntityType",
                coalesce(NEW."EntityId", ''),
                coalesce(NEW."Changes"::text, ''),
                NEW."CorrelationId"), 'UTF8')), 'hex');
            RETURN NEW;
        END
        $$;

        ALTER TABLE "Access"."RoleAssignment" DROP CONSTRAINT "EX_RoleAssignment_NoOverlap";
        ALTER TABLE "Access"."RoleAssignment" ADD CONSTRAINT "EX_RoleAssignment_NoOverlap"
            EXCLUDE USING gist (
                "UserId" WITH =,
                "Role" WITH =,
                daterange("FromDate", "ToDate", '[]') WITH &&);
        """;

    /// <summary>Runs last on the way down, once the per-building indexes are gone.</summary>
    public const string RestoreSingleIndexes = """
        CREATE UNIQUE INDEX "IX_Building_Single" ON "Building"."Building" ((true));
        CREATE UNIQUE INDEX "IX_ManagementTerm_Open" ON "Access"."ManagementTerm" ((true)) WHERE "EndedAt" IS NULL;
        """;
}
