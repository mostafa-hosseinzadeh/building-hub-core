using BuildingHub.Infrastructure.Persistence;

namespace BuildingHub.Infrastructure.Migrations.SqlServer.Migrations;

/// <summary>
/// The SQL Server forms of the rules PostgreSQL keeps with exclusion constraints, unique indexes on a constant and
/// audit triggers (ADR 0017; docs/database/README.md). Batches are separated by <c>GO</c>, which EF Core splits on.
/// A refused row raises <see cref="SqlServerSafetyNets.ConstraintError"/> with the PostgreSQL constraint's name.
/// </summary>
internal static class SafetyNetsSql
{
    private const string OpenEnd = "'9999-12-31'";

    public static string Up => string.Join(
        "\nGO\n",
        SingleBuilding,
        OpenManagementTerm,
        AuditAppendOnly,
        AuditChain,
        Overlap("Building", "ApartmentAttributeValue", SqlServerSafetyNets.ApartmentAttributeValueNoOverlapTrigger,
            "EX_ApartmentAttributeValue_NoOverlap", ["ApartmentId", "Attribute"], "EffectiveFrom", "EffectiveTo"),
        Overlap("People", "Tenure", SqlServerSafetyNets.TenureNoOverlapTrigger,
            "EX_Tenure_NoOverlap", ["ApartmentId", "Kind"], "FromDate", "ToDate"),
        Overlap("People", "Headcount", SqlServerSafetyNets.HeadcountNoOverlapTrigger,
            "EX_Headcount_NoOverlap", ["ApartmentId"], "FromDate", "ToDate"),
        Overlap("People", "VacancyPeriod", SqlServerSafetyNets.VacancyPeriodNoOverlapTrigger,
            "EX_VacancyPeriod_NoOverlap", ["ApartmentId"], "FromDate", "ToDate"),
        Overlap("Access", "RoleAssignment", SqlServerSafetyNets.RoleAssignmentNoOverlapTrigger,
            "EX_RoleAssignment_NoOverlap", ["UserId", "Role"], "FromDate", "ToDate"));

    public static string Down => $"""
        DROP TRIGGER "Access"."{SqlServerSafetyNets.RoleAssignmentNoOverlapTrigger}";
        DROP TRIGGER "People"."{SqlServerSafetyNets.VacancyPeriodNoOverlapTrigger}";
        DROP TRIGGER "People"."{SqlServerSafetyNets.HeadcountNoOverlapTrigger}";
        DROP TRIGGER "People"."{SqlServerSafetyNets.TenureNoOverlapTrigger}";
        DROP TRIGGER "Building"."{SqlServerSafetyNets.ApartmentAttributeValueNoOverlapTrigger}";
        DROP TRIGGER "Audit"."{SqlServerSafetyNets.AuditEventChainTrigger}";
        DROP TRIGGER "Audit"."{SqlServerSafetyNets.AuditEventNoChangeTrigger}";
        DROP TABLE "Audit"."AuditEventTruncateGuard";
        DROP INDEX "IX_ManagementTerm_Open" ON "Access"."ManagementTerm";
        ALTER TABLE "Access"."ManagementTerm" DROP COLUMN "OpenTerm";
        DROP INDEX "IX_Building_Single" ON "Building"."Building";
        ALTER TABLE "Building"."Building" DROP COLUMN "SingleRow";
        """;

    // A single building (R-0001 FR-1): a unique index on a constant, as on PostgreSQL. SQL Server indexes only
    // columns, so the constant is a persisted computed column the application never reads.
    private const string SingleBuilding = """
        ALTER TABLE "Building"."Building" ADD "SingleRow" AS CAST(1 AS bit) PERSISTED;
        CREATE UNIQUE INDEX "IX_Building_Single" ON "Building"."Building" ("SingleRow");
        """;

    // One open management term (R-0004 FR-2).
    private const string OpenManagementTerm = """
        ALTER TABLE "Access"."ManagementTerm" ADD "OpenTerm" AS CAST(1 AS bit) PERSISTED;
        CREATE UNIQUE INDEX "IX_ManagementTerm_Open" ON "Access"."ManagementTerm" ("OpenTerm") WHERE "EndedAt" IS NULL;
        """;

    // Audit events are append-only. TRUNCATE fires no trigger, but SQL Server refuses it on a table that a foreign
    // key references, so an always-empty table holds one.
    private static string AuditAppendOnly => $"""
        CREATE TABLE "Audit"."AuditEventTruncateGuard" (
            "AuditEventId" bigint NULL
                CONSTRAINT "FK_AuditEventTruncateGuard_AuditEvent" REFERENCES "Audit"."AuditEvent" ("Id"),
            CONSTRAINT "CK_AuditEventTruncateGuard_Empty" CHECK (1 = 0));
        GO
        CREATE TRIGGER "Audit"."{SqlServerSafetyNets.AuditEventNoChangeTrigger}" ON "Audit"."AuditEvent"
        AFTER UPDATE, DELETE AS
        BEGIN
            SET NOCOUNT ON;
            -- The chain trigger fills in the hashes of new rows; nothing else may change a row.
            IF TRIGGER_NESTLEVEL(OBJECT_ID(N'Audit.{SqlServerSafetyNets.AuditEventChainTrigger}')) > 0 RETURN;
            IF NOT EXISTS (SELECT 1 FROM deleted) RETURN;
            THROW {SqlServerSafetyNets.AppendOnlyError}, N'Audit events are append-only.', 1;
        END
        """;

    // The hash chain. Keep the formula identical to AuditEvent.ComputeHash and the PostgreSQL trigger: fields joined
    // by U+001F, OccurredAt in UTC with microseconds, SHA-256 of the UTF-8 text, lower-case hex. SQL Server has no
    // BEFORE trigger, so identities are assigned before this runs: the application takes the chain lock before the
    // insert (BuildingHubDbContext), and a row inserted without it, which could break the order, is refused.
    private static string AuditChain => $$"""
        CREATE TRIGGER "Audit"."{{SqlServerSafetyNets.AuditEventChainTrigger}}" ON "Audit"."AuditEvent"
        AFTER INSERT AS
        BEGIN
            SET NOCOUNT ON;
            IF NOT EXISTS (SELECT 1 FROM inserted) RETURN;

            DECLARE @lock int;
            EXEC @lock = sp_getapplock @Resource = N'Audit.AuditEvent chain', @LockMode = 'Exclusive', @LockOwner = 'Transaction';
            IF @lock < 0 THROW {{SqlServerSafetyNets.AppendOnlyError}}, N'The audit chain lock was not granted.', 1;

            DECLARE @first bigint = (SELECT MIN("Id") FROM inserted);
            IF EXISTS (SELECT 1 FROM "Audit"."AuditEvent" AS e WHERE e."Id" > @first AND NOT EXISTS (SELECT 1 FROM inserted AS i WHERE i."Id" = e."Id"))
                THROW {{SqlServerSafetyNets.AppendOnlyError}}, N'Audit events are inserted under the chain lock, in order.', 1;

            DECLARE @previous nvarchar(64) = (SELECT TOP (1) "Hash" FROM "Audit"."AuditEvent" WHERE "Id" < @first ORDER BY "Id" DESC);
            DECLARE @id bigint, @fields nvarchar(max), @hash nvarchar(64);
            DECLARE chain CURSOR LOCAL FAST_FORWARD FOR
                SELECT i."Id", CONCAT_WS(NCHAR(31),
                    CONCAT(
                        CONVERT(nvarchar(19), CAST(SWITCHOFFSET(i."OccurredAt", '+00:00') AS datetime2(7)), 126),
                        N'.', RIGHT(CONCAT(N'000000', DATEPART(MICROSECOND, i."OccurredAt")), 6), N'Z'),
                    ISNULL(CAST(i."UserId" AS nvarchar(20)), N''),
                    ISNULL(i."ActingRole", N''),
                    i."Channel",
                    i."Action",
                    i."EntityType",
                    ISNULL(i."EntityId", N''),
                    ISNULL(i."Changes", N''),
                    i."CorrelationId")
                FROM inserted AS i ORDER BY i."Id";
            OPEN chain;
            FETCH NEXT FROM chain INTO @id, @fields;
            WHILE @@FETCH_STATUS = 0
            BEGIN
                SET @hash = LOWER(CONVERT(nvarchar(64), HASHBYTES('SHA2_256',
                    CAST(CONCAT(ISNULL(@previous, N''), NCHAR(31), @fields) COLLATE Latin1_General_100_BIN2_UTF8 AS varchar(max))), 2));
                UPDATE "Audit"."AuditEvent" SET "PreviousHash" = @previous, "Hash" = @hash WHERE "Id" = @id;
                SET @previous = @hash;
                FETCH NEXT FROM chain INTO @id, @fields;
            END
            CLOSE chain;
            DEALLOCATE chain;
        END
        """;

    /// <summary>
    /// No two rows with the same <paramref name="keys"/> cover a common day. The end date is inclusive; null is
    /// open-ended; a null in one of <paramref name="nullableKeys"/> equals another null. The range locks of UPDLOCK,
    /// HOLDLOCK keep a concurrent writer from slipping a row in; when two collide, SQL Server picks a deadlock victim,
    /// which the execution strategy retries.
    /// </summary>
    internal static string Overlap(string schema, string table, string trigger, string constraint, string[] keys, string from, string to, string[] nullableKeys = null)
    {
        var sameKeys = string.Join(" AND ", (nullableKeys ?? []).Select(k => $"ISNULL(t.\"{k}\", 0) = ISNULL(i.\"{k}\", 0)")
            .Concat(keys.Select(k => $"t.\"{k}\" = i.\"{k}\"")));
        return $"""
            CREATE TRIGGER "{schema}"."{trigger}" ON "{schema}"."{table}"
            AFTER INSERT, UPDATE AS
            BEGIN
                SET NOCOUNT ON;
                IF EXISTS (
                    SELECT 1
                    FROM inserted AS i
                    JOIN "{schema}"."{table}" AS t WITH (UPDLOCK, HOLDLOCK)
                        ON {sameKeys} AND t."Id" <> i."Id"
                    WHERE t."{from}" <= ISNULL(i."{to}", {OpenEnd}) AND i."{from}" <= ISNULL(t."{to}", {OpenEnd}))
                    THROW {SqlServerSafetyNets.ConstraintError}, N'{constraint}', 1;
            END
            """;
    }
}
