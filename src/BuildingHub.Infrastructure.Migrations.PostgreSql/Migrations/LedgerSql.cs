namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations;

/// <summary>Hand-written SQL of the Ledger migration (DBC-01; ADR 0004): the rules of the journal hold even when the
/// application is bypassed. A refused row names its rule as the constraint, as a CHECK constraint would.</summary>
internal static class LedgerSql
{
    /// <summary>Runs last.</summary>
    public const string Up = """
        -- Fiscal years of a building never overlap (R-0007 FR-5). "EndDate" is inclusive.
        ALTER TABLE "Ledger"."FiscalYear" ADD CONSTRAINT "EX_FiscalYear_NoOverlap"
            EXCLUDE USING gist (
                "TenantId" WITH =,
                daterange("StartDate", "EndDate", '[]') WITH &&);

        -- A posted entry never changes and is never deleted (R-0007 FR-3).
        CREATE FUNCTION "Ledger"."RefuseJournalChange"() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            RAISE EXCEPTION 'Posted journal entries never change.' USING ERRCODE = 'restrict_violation';
        END
        $$;
        CREATE TRIGGER "TR_JournalEntry_NoChange" BEFORE UPDATE OR DELETE OR TRUNCATE ON "Ledger"."JournalEntry"
            FOR EACH STATEMENT EXECUTE FUNCTION "Ledger"."RefuseJournalChange"();
        CREATE TRIGGER "TR_JournalLine_NoChange" BEFORE UPDATE OR DELETE OR TRUNCATE ON "Ledger"."JournalLine"
            FOR EACH STATEMENT EXECUTE FUNCTION "Ledger"."RefuseJournalChange"();

        -- An entry falls in its fiscal year, and nothing is added to a closed year (R-0007 FR-7). The share lock makes
        -- closing the year wait for this transaction, and this row wait for a year being closed.
        CREATE FUNCTION "Ledger"."RequireOpenYear"() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            entry "Ledger"."JournalEntry";
        BEGIN
            IF TG_TABLE_NAME = 'JournalEntry' THEN
                entry := NEW;
            ELSE
                SELECT * INTO entry FROM "Ledger"."JournalEntry" WHERE "Id" = NEW."JournalEntryId";
            END IF;
            PERFORM 1 FROM "Ledger"."FiscalYear" AS y
                WHERE y."Id" = entry."FiscalYearId" AND y."Status" = 'Open' AND entry."EntryDate" BETWEEN y."StartDate" AND y."EndDate"
                FOR SHARE;
            IF NOT FOUND THEN
                RAISE EXCEPTION 'The fiscal year of the entry is closed or does not contain its date.'
                    USING ERRCODE = 'check_violation', CONSTRAINT = 'CK_JournalEntry_OpenYear';
            END IF;
            RETURN NEW;
        END
        $$;
        CREATE TRIGGER "TR_JournalEntry_OpenYear" BEFORE INSERT ON "Ledger"."JournalEntry"
            FOR EACH ROW EXECUTE FUNCTION "Ledger"."RequireOpenYear"();
        CREATE TRIGGER "TR_JournalLine_OpenYear" BEFORE INSERT ON "Ledger"."JournalLine"
            FOR EACH ROW EXECUTE FUNCTION "Ledger"."RequireOpenYear"();

        -- Every entry has lines and balances within each fund (R-0007 FR-3, AC-1), checked at the end of the
        -- transaction, when all its lines are there.
        CREATE FUNCTION "Ledger"."RequireFundBalance"() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            entry bigint;
        BEGIN
            IF TG_TABLE_NAME = 'JournalEntry' THEN
                entry := NEW."Id";
            ELSE
                entry := NEW."JournalEntryId";
            END IF;
            IF NOT EXISTS (SELECT 1 FROM "Ledger"."JournalLine" WHERE "JournalEntryId" = entry)
                OR EXISTS (
                    SELECT 1 FROM "Ledger"."JournalLine" WHERE "JournalEntryId" = entry
                    GROUP BY "FundId" HAVING sum("Debit") <> sum("Credit")) THEN
                RAISE EXCEPTION 'The debits and credits of each fund of an entry must be equal.'
                    USING ERRCODE = 'check_violation', CONSTRAINT = 'CK_JournalEntry_FundBalance';
            END IF;
            RETURN NULL;
        END
        $$;
        CREATE CONSTRAINT TRIGGER "TR_JournalEntry_FundBalance" AFTER INSERT ON "Ledger"."JournalEntry"
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION "Ledger"."RequireFundBalance"();
        CREATE CONSTRAINT TRIGGER "TR_JournalLine_FundBalance" AFTER INSERT ON "Ledger"."JournalLine"
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION "Ledger"."RequireFundBalance"();
        """;

    /// <summary>Of the migration IdempotencyRecords: the balance check finds an entry's lines through the index on the
    /// building and the entry. Without the building it read the whole journal for every new line.</summary>
    public const string BalanceWithinBuilding = """
        CREATE OR REPLACE FUNCTION "Ledger"."RequireFundBalance"() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            entry bigint;
        BEGIN
            IF TG_TABLE_NAME = 'JournalEntry' THEN
                entry := NEW."Id";
            ELSE
                entry := NEW."JournalEntryId";
            END IF;
            IF NOT EXISTS (SELECT 1 FROM "Ledger"."JournalLine" WHERE "TenantId" = NEW."TenantId" AND "JournalEntryId" = entry)
                OR EXISTS (
                    SELECT 1 FROM "Ledger"."JournalLine" WHERE "TenantId" = NEW."TenantId" AND "JournalEntryId" = entry
                    GROUP BY "FundId" HAVING sum("Debit") <> sum("Credit")) THEN
                RAISE EXCEPTION 'The debits and credits of each fund of an entry must be equal.'
                    USING ERRCODE = 'check_violation', CONSTRAINT = 'CK_JournalEntry_FundBalance';
            END IF;
            RETURN NULL;
        END
        $$;
        """;

    /// <summary>Of the migration EntrySeals: the triggers of the entry on its signed copy (ADR 0025).</summary>
    public const string Seals = """
        CREATE TRIGGER "TR_EntrySeal_NoChange" BEFORE UPDATE OR DELETE OR TRUNCATE ON "Ledger"."EntrySeal"
            FOR EACH STATEMENT EXECUTE FUNCTION "Ledger"."RefuseJournalChange"();
        CREATE TRIGGER "TR_EntrySeal_OpenYear" BEFORE INSERT ON "Ledger"."EntrySeal"
            FOR EACH ROW EXECUTE FUNCTION "Ledger"."RequireOpenYear"();
        """;

    /// <summary>Runs last on the way down: the triggers go with their tables, the functions stay behind.</summary>
    public const string Down = """
        DROP FUNCTION "Ledger"."RequireFundBalance"();
        DROP FUNCTION "Ledger"."RequireOpenYear"();
        DROP FUNCTION "Ledger"."RefuseJournalChange"();
        """;
}
