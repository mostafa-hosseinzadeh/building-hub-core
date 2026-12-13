namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations;

/// <summary>Hand-written SQL of the AccountsAndScopes migration (DBC-01).</summary>
internal static class AccountsAndScopesSql
{
    /// <summary>Runs before the phone column becomes required: every account needs a phone number (R-0003 FR-8), and
    /// numbers stored in the earlier national form (<c>0912…</c>) move to international form (<c>+98912…</c>).</summary>
    public const string PhonesUp = """
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM "Access"."UserAccount" WHERE "PhoneNumber" IS NULL) THEN
                RAISE EXCEPTION 'Every account needs a phone number (R-0003 FR-8). Give one to each account without, then run the migration again.';
            END IF;
        END
        $$;

        UPDATE "Access"."UserAccount" SET "PhoneNumber" = '+98' || substr("PhoneNumber", 2) WHERE "PhoneNumber" LIKE '0%';
        UPDATE "People"."Person" SET "Phone" = '+98' || substr("Phone", 2) WHERE "Phone" LIKE '0%';
        """;

    public const string PhonesDown = """
        UPDATE "People"."Person" SET "Phone" = '0' || substr("Phone", 4) WHERE "Phone" LIKE '+98%';
        UPDATE "Access"."UserAccount" SET "PhoneNumber" = '0' || substr("PhoneNumber", 4) WHERE "PhoneNumber" LIKE '+98%';
        """;

    public const string Up = """
        -- Assignments of one role to one user never overlap (R-0004 FR-3). "ToDate" is inclusive; null is open-ended.
        ALTER TABLE "Access"."RoleAssignment" ADD CONSTRAINT "EX_RoleAssignment_NoOverlap"
            EXCLUDE USING gist (
                "UserId" WITH =,
                "Role" WITH =,
                daterange("FromDate", "ToDate", '[]') WITH &&);

        -- The hash chain now covers the channel (R-0021). Keep the formula identical to AuditEvent.ComputeHash.
        -- Events stored before this migration keep their hashes; no installation had been released then.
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
        """;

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
                NEW."Action",
                NEW."EntityType",
                coalesce(NEW."EntityId", ''),
                coalesce(NEW."Changes"::text, ''),
                NEW."CorrelationId"), 'UTF8')), 'hex');
            RETURN NEW;
        END
        $$;

        ALTER TABLE "Access"."RoleAssignment" DROP CONSTRAINT "EX_RoleAssignment_NoOverlap";
        """;
}
