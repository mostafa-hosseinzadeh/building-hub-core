using BuildingHub.Infrastructure.Persistence;

namespace BuildingHub.Infrastructure.Migrations.SqlServer.Migrations;

/// <summary>Hand-written SQL of the Ledger migration (DBC-01; ADR 0004), the SQL Server forms of the PostgreSQL
/// migration's. The balance of each fund has no trigger here, since SQL Server cannot defer one to the end of the
/// transaction: <c>LedgerPostingService</c> checks it (docs/database/README.md). Batches are separated by
/// <c>GO</c>.</summary>
internal static class LedgerSql
{
    /// <summary>Runs last.</summary>
    public static string Up => string.Join(
        "\nGO\n",
        SafetyNetsSql.Overlap("Ledger", "FiscalYear", SqlServerSafetyNets.FiscalYearNoOverlapTrigger,
            "EX_FiscalYear_NoOverlap", ["TenantId"], "StartDate", "EndDate"),
        NoChange("JournalEntry", SqlServerSafetyNets.JournalEntryNoChangeTrigger),
        NoChange("JournalLine", SqlServerSafetyNets.JournalLineNoChangeTrigger),
        TruncateGuard,
        OpenYear("JournalEntry", SqlServerSafetyNets.JournalEntryOpenYearTrigger, "inserted AS e"),
        OpenYear("JournalLine", SqlServerSafetyNets.JournalLineOpenYearTrigger,
            "inserted AS l JOIN \"Ledger\".\"JournalEntry\" AS e ON e.\"Id\" = l.\"JournalEntryId\""));

    /// <summary>Runs first on the way down; the triggers go with their tables.</summary>
    public const string Down = """DROP TABLE "Ledger"."JournalLineTruncateGuard";""";

    /// <summary>Of the migration EntrySeals: the triggers of the entry on its signed copy (ADR 0025).</summary>
    public static string Seals => string.Join(
        "\nGO\n",
        NoChange("EntrySeal", SqlServerSafetyNets.EntrySealNoChangeTrigger),
        """
        CREATE TABLE "Ledger"."EntrySealTruncateGuard" (
            "JournalEntryId" bigint NULL
                CONSTRAINT "FK_EntrySealTruncateGuard_EntrySeal" REFERENCES "Ledger"."EntrySeal" ("JournalEntryId"),
            CONSTRAINT "CK_EntrySealTruncateGuard_Empty" CHECK (1 = 0));
        """,
        OpenYear("EntrySeal", SqlServerSafetyNets.EntrySealOpenYearTrigger,
            "inserted AS s JOIN \"Ledger\".\"JournalEntry\" AS e ON e.\"Id\" = s.\"JournalEntryId\""));

    /// <summary>Runs first on the way down of EntrySeals.</summary>
    public const string SealsDown = """DROP TABLE "Ledger"."EntrySealTruncateGuard";""";

    // TRUNCATE fires no trigger, but SQL Server refuses it on a table that a foreign key references. JournalLine
    // references JournalEntry already; nothing references JournalLine, so an always-empty table does.
    private const string TruncateGuard = """
        CREATE TABLE "Ledger"."JournalLineTruncateGuard" (
            "JournalLineId" bigint NULL
                CONSTRAINT "FK_JournalLineTruncateGuard_JournalLine" REFERENCES "Ledger"."JournalLine" ("Id"),
            CONSTRAINT "CK_JournalLineTruncateGuard_Empty" CHECK (1 = 0));
        """;

    // A posted entry never changes and is never deleted (R-0007 FR-3).
    private static string NoChange(string table, string trigger) => $"""
        CREATE TRIGGER "Ledger"."{trigger}" ON "Ledger"."{table}"
        AFTER UPDATE, DELETE AS
        BEGIN
            SET NOCOUNT ON;
            IF NOT EXISTS (SELECT 1 FROM deleted) RETURN;
            THROW {SqlServerSafetyNets.AppendOnlyError}, N'Posted journal entries never change.', 1;
        END
        """;

    // An entry falls in its fiscal year, and nothing is added to a closed year (R-0007 FR-7). HOLDLOCK keeps the year
    // from being closed until this transaction ends.
    private static string OpenYear(string table, string trigger, string entries) => $"""
        CREATE TRIGGER "Ledger"."{trigger}" ON "Ledger"."{table}"
        AFTER INSERT AS
        BEGIN
            SET NOCOUNT ON;
            IF EXISTS (
                SELECT 1
                FROM {entries}
                WHERE NOT EXISTS (
                    SELECT 1 FROM "Ledger"."FiscalYear" AS y WITH (HOLDLOCK)
                    WHERE y."Id" = e."FiscalYearId" AND y."Status" = 'Open' AND e."EntryDate" BETWEEN y."StartDate" AND y."EndDate"))
                THROW {SqlServerSafetyNets.ConstraintError}, N'CK_JournalEntry_OpenYear', 1;
        END
        """;
}
