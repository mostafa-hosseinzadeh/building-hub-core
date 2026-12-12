namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations;

/// <summary>Hand-written SQL of the AccessFoundation migration (DBC-01): rules the EF model cannot express.</summary>
internal static class AccessFoundationSql
{
    public const string Up = """
        -- One building per installation (R-0001 FR-1).
        CREATE UNIQUE INDEX "IX_Building_Single" ON "Building"."Building" ((true));

        -- Exactly one open management term (R-0004 FR-2).
        CREATE UNIQUE INDEX "IX_ManagementTerm_Open" ON "Access"."ManagementTerm" ((true)) WHERE "EndedAt" IS NULL;

        -- Audit events are append-only (docs/database/README.md).
        CREATE FUNCTION "Audit"."RejectAuditChange"() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            RAISE EXCEPTION 'Audit events are append-only.' USING ERRCODE = 'restrict_violation';
        END
        $$;

        CREATE TRIGGER "AuditEventNoUpdateOrDelete" BEFORE UPDATE OR DELETE ON "Audit"."AuditEvent"
            FOR EACH ROW EXECUTE FUNCTION "Audit"."RejectAuditChange"();
        CREATE TRIGGER "AuditEventNoTruncate" BEFORE TRUNCATE ON "Audit"."AuditEvent"
            FOR EACH STATEMENT EXECUTE FUNCTION "Audit"."RejectAuditChange"();

        -- The hash chain. Under a transaction-level advisory lock, the trigger takes the next identity value, so the
        -- chain follows "Id" order, and computes the hash. Keep the formula identical to AuditEvent.ComputeHash.
        CREATE FUNCTION "Audit"."ChainAuditEvent"() RETURNS trigger LANGUAGE plpgsql AS $$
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

        CREATE TRIGGER "AuditEventChain" BEFORE INSERT ON "Audit"."AuditEvent"
            FOR EACH ROW EXECUTE FUNCTION "Audit"."ChainAuditEvent"();
        """;

    public const string Down = """
        DROP TRIGGER "AuditEventChain" ON "Audit"."AuditEvent";
        DROP TRIGGER "AuditEventNoTruncate" ON "Audit"."AuditEvent";
        DROP TRIGGER "AuditEventNoUpdateOrDelete" ON "Audit"."AuditEvent";
        DROP FUNCTION "Audit"."ChainAuditEvent"();
        DROP FUNCTION "Audit"."RejectAuditChange"();
        DROP INDEX "Access"."IX_ManagementTerm_Open";
        DROP INDEX "Building"."IX_Building_Single";
        """;
}
