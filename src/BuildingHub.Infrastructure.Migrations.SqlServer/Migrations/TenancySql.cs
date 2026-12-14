using BuildingHub.Infrastructure.Persistence;

namespace BuildingHub.Infrastructure.Migrations.SqlServer.Migrations;

/// <summary>Hand-written SQL of the Tenancy migration (DBC-01; ADR 0020), the SQL Server forms of the PostgreSQL
/// migration's. Batches are separated by <c>GO</c>.</summary>
internal static class TenancySql
{
    /// <summary>The route the building of an existing installation gets; its manager can change it later.</summary>
    public const string FirstRoute = "building-1";

    /// <summary>Runs first: the single-building and single-open-term indexes on a constant column give way to the
    /// per-building indexes of the model, which keep their names.</summary>
    public const string DropSingleIndexes = """
        DROP INDEX "IX_ManagementTerm_Open" ON "Access"."ManagementTerm";
        ALTER TABLE "Access"."ManagementTerm" DROP COLUMN "OpenTerm";
        DROP INDEX "IX_Building_Single" ON "Building"."Building";
        ALTER TABLE "Building"."Building" DROP COLUMN "SingleRow";
        """;

    /// <summary>Runs once the tenant table exists and before the keys to it: the building of an existing installation
    /// becomes the first tenant, and every row of it is stamped. Administrator assignments stay on the platform;
    /// earlier audit events stay in the platform chain, so their hashes still verify.</summary>
    public const string FirstTenant = $$"""
        INSERT INTO "Tenancy"."Tenant" ("Route", "Status", "CreatedAt")
        SELECT '{{FirstRoute}}', 'Active', SYSDATETIMEOFFSET() WHERE EXISTS (SELECT 1 FROM "Building"."Building");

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

    /// <summary>A user's assignments of one role never overlap within one building, or on the platform; and one hash
    /// chain per building plus one for the platform. The other overlap triggers need no tenant: their keys are rows
    /// of one building already.</summary>
    public static string Up => string.Join(
        "\nGO\n",
        $"""DROP TRIGGER "Access"."{SqlServerSafetyNets.RoleAssignmentNoOverlapTrigger}";""",
        SafetyNetsSql.Overlap("Access", "RoleAssignment", SqlServerSafetyNets.RoleAssignmentNoOverlapTrigger,
            "EX_RoleAssignment_NoOverlap", ["UserId", "Role"], "FromDate", "ToDate", ["TenantId"]),
        $"""DROP TRIGGER "Audit"."{SqlServerSafetyNets.AuditEventChainTrigger}";""",
        ChainPerTenant);

    /// <summary>Runs first on the way down. Going down keeps one building only: it fails when there are more.</summary>
    public static string Down => string.Join(
        "\nGO\n",
        $"""DROP TRIGGER "Audit"."{SqlServerSafetyNets.AuditEventChainTrigger}";""",
        SingleChain,
        $"""DROP TRIGGER "Access"."{SqlServerSafetyNets.RoleAssignmentNoOverlapTrigger}";""",
        SafetyNetsSql.Overlap("Access", "RoleAssignment", SqlServerSafetyNets.RoleAssignmentNoOverlapTrigger,
            "EX_RoleAssignment_NoOverlap", ["UserId", "Role"], "FromDate", "ToDate"));

    /// <summary>Runs last on the way down, once the per-building indexes are gone.</summary>
    public const string RestoreSingleIndexes = """
        ALTER TABLE "Building"."Building" ADD "SingleRow" AS CAST(1 AS bit) PERSISTED;
        GO
        CREATE UNIQUE INDEX "IX_Building_Single" ON "Building"."Building" ("SingleRow");
        GO
        ALTER TABLE "Access"."ManagementTerm" ADD "OpenTerm" AS CAST(1 AS bit) PERSISTED;
        GO
        CREATE UNIQUE INDEX "IX_ManagementTerm_Open" ON "Access"."ManagementTerm" ("OpenTerm") WHERE "EndedAt" IS NULL;
        """;

    // The fields of one event as the hash joins them. Keep identical to AuditEvent.ComputeHash and the PostgreSQL
    // trigger: fields joined by U+001F, OccurredAt in UTC with microseconds. The tenant is not hashed (ADR 0022).
    private const string Fields = """
        CONCAT_WS(NCHAR(31),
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
        """;

    // One chain per building and one for the platform. For each chain the new rows join, in the order of the lock
    // names: take its lock (the application took it before the insert, BuildingHubDbContext), refuse rows that would
    // break its order, and link the new rows to the chain's last hash.
    private static string ChainPerTenant => $$"""
        CREATE TRIGGER "Audit"."{{SqlServerSafetyNets.AuditEventChainTrigger}}" ON "Audit"."AuditEvent"
        AFTER INSERT AS
        BEGIN
            SET NOCOUNT ON;
            IF NOT EXISTS (SELECT 1 FROM inserted) RETURN;

            DECLARE @tenant bigint, @resource nvarchar(255), @lock int, @first bigint, @previous nvarchar(64);
            DECLARE @id bigint, @fields nvarchar(max), @hash nvarchar(64);
            DECLARE chains CURSOR LOCAL FAST_FORWARD FOR
                SELECT c."TenantId", c."Resource"
                FROM (SELECT DISTINCT "TenantId",
                        CASE WHEN "TenantId" IS NULL THEN N'Audit.AuditEvent chain'
                             ELSE CONCAT(N'Audit.AuditEvent chain ', "TenantId") END AS "Resource"
                      FROM inserted) AS c
                ORDER BY c."Resource";
            OPEN chains;
            FETCH NEXT FROM chains INTO @tenant, @resource;
            WHILE @@FETCH_STATUS = 0
            BEGIN
                EXEC @lock = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction';
                IF @lock < 0 THROW {{SqlServerSafetyNets.AppendOnlyError}}, N'The audit chain lock was not granted.', 1;

                SET @first = (SELECT MIN("Id") FROM inserted
                    WHERE "TenantId" = @tenant OR ("TenantId" IS NULL AND @tenant IS NULL));
                IF EXISTS (SELECT 1 FROM "Audit"."AuditEvent" AS e
                    WHERE e."Id" > @first AND (e."TenantId" = @tenant OR (e."TenantId" IS NULL AND @tenant IS NULL))
                      AND NOT EXISTS (SELECT 1 FROM inserted AS i WHERE i."Id" = e."Id"))
                    THROW {{SqlServerSafetyNets.AppendOnlyError}}, N'Audit events are inserted under the chain lock, in order.', 1;

                SET @previous = (SELECT TOP (1) "Hash" FROM "Audit"."AuditEvent"
                    WHERE "Id" < @first AND ("TenantId" = @tenant OR ("TenantId" IS NULL AND @tenant IS NULL))
                    ORDER BY "Id" DESC);
                DECLARE events CURSOR LOCAL FAST_FORWARD FOR
                    SELECT i."Id", {{Fields}}
                    FROM inserted AS i
                    WHERE i."TenantId" = @tenant OR (i."TenantId" IS NULL AND @tenant IS NULL)
                    ORDER BY i."Id";
                OPEN events;
                FETCH NEXT FROM events INTO @id, @fields;
                WHILE @@FETCH_STATUS = 0
                BEGIN
                    SET @hash = LOWER(CONVERT(nvarchar(64), HASHBYTES('SHA2_256',
                        CAST(CONCAT(ISNULL(@previous, N''), NCHAR(31), @fields) COLLATE Latin1_General_100_BIN2_UTF8 AS varchar(max))), 2));
                    UPDATE "Audit"."AuditEvent" SET "PreviousHash" = @previous, "Hash" = @hash WHERE "Id" = @id;
                    SET @previous = @hash;
                    FETCH NEXT FROM events INTO @id, @fields;
                END
                CLOSE events;
                DEALLOCATE events;

                FETCH NEXT FROM chains INTO @tenant, @resource;
            END
            CLOSE chains;
            DEALLOCATE chains;
        END
        """;

    // The single chain of the Baseline migration, for the way down.
    private static string SingleChain => $$"""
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
                SELECT i."Id", {{Fields}}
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
}
