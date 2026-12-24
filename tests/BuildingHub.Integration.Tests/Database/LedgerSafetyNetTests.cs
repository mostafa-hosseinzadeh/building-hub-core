using System.Data.Common;
using BuildingHub.Infrastructure.Persistence;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Integration.Tests.Database;

/// <summary>The ledger's own rules in the database, written to directly (R-0007 FR-3, FR-4, FR-7; ADR 0004): they hold
/// even when <c>LedgerPostingService</c> is bypassed.</summary>
public sealed class LedgerSafetyNetTests(DatabaseFixture database) : IAsyncLifetime
{
    private static readonly DateOnly Start = new(2025, 3, 21);
    private static readonly DateOnly End = new(2026, 3, 20);
    private static readonly DateTimeOffset Moment = new(2025, 3, 21, 8, 0, 0, TimeSpan.Zero);
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private BuildingHubDbContext _db = null!;
    private long _user;
    private long _tenant;
    private long _year;
    private long _account;
    private long _ownerFund;
    private long _reserveFund;

    public async ValueTask InitializeAsync()
    {
        _db = new BuildingHubDbContext(database.Options(await database.CreateMigratedDatabaseAsync()));
        await _db.Database.ExecuteSqlAsync($"""
            INSERT INTO "Access"."UserAccount" ("DisplayName", "CreatedAt", "EmailConfirmed", "PhoneNumber", "PhoneNumberConfirmed",
                "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
            VALUES ('Sample User', {Moment}, {false}, '+989120000001', {false}, {false}, {true}, 0)
            """, _token);
        _user = await IdAsync($"""SELECT "Id" AS "Value" FROM "Access"."UserAccount" """);
        _tenant = await InsertTenantAsync("tower-a");
        _year = await InsertYearAsync(_tenant, Start, End);
        await _db.Database.ExecuteSqlAsync($"""
            INSERT INTO "Ledger"."Account" ("TenantId", "Code", "NameFa", "NameEn", "Type", "IsSystem", "IsActive", "CreatedAt")
            VALUES ({_tenant}, '1100', 'Sample', 'Sample', 'Asset', {true}, {true}, {Moment})
            """, _token);
        _account = await IdAsync($"""SELECT "Id" AS "Value" FROM "Ledger"."Account" """);
        await _db.Database.ExecuteSqlAsync($"""
            INSERT INTO "Ledger"."Fund" ("TenantId", "Code", "NameFa", "NameEn", "CreatedAt")
            VALUES ({_tenant}, 'Owner', 'Sample', 'Sample', {Moment}), ({_tenant}, 'Reserve', 'Sample', 'Sample', {Moment})
            """, _token);
        _ownerFund = await IdAsync($"""SELECT "Id" AS "Value" FROM "Ledger"."Fund" WHERE "Code" = 'Owner'""");
        _reserveFund = await IdAsync($"""SELECT "Id" AS "Value" FROM "Ledger"."Fund" WHERE "Code" = 'Reserve'""");
    }

    public async ValueTask DisposeAsync() => await _db.DisposeAsync();

    [Fact]
    public async Task Posted_entries_and_lines_are_never_changed_deleted_or_truncated()
    {
        await InsertSealAsync(await InsertEntryAsync(1, Start, (_ownerFund, 100, 0), (_ownerFund, 0, 100)), 1);
        if (database.OnSqlServer)
        {
            // There the foreign key of the lines refuses the delete before the trigger runs, so an entry without
            // lines, which only SQL Server lets in, tests the trigger.
            await InsertEntryAsync(2, Start);
        }

        string[] attempts =
        [
            """UPDATE "Ledger"."JournalEntry" SET "Description" = 'Other'""",
            """DELETE FROM "Ledger"."JournalEntry" WHERE "Number" = 2""",
            """UPDATE "Ledger"."JournalLine" SET "Debit" = "Debit" * 2, "Credit" = "Credit" * 2""",
            """DELETE FROM "Ledger"."JournalLine" """,
            """TRUNCATE TABLE "Ledger"."JournalLine" """,
            """UPDATE "Ledger"."EntrySeal" SET "Content" = 'Other'""",
            """DELETE FROM "Ledger"."EntrySeal" """,
            """TRUNCATE TABLE "Ledger"."EntrySeal" """,
        ];
        foreach (var attempt in attempts)
        {
            DatabaseErrors.AssertAppendOnly(await Assert.ThrowsAnyAsync<DbException>(() => _db.Database.ExecuteSqlRawAsync(attempt, _token)));
        }

        var error = await Assert.ThrowsAnyAsync<DbException>(() => _db.Database.ExecuteSqlRawAsync(
            database.OnSqlServer ? """TRUNCATE TABLE "Ledger"."JournalEntry" """ : """TRUNCATE TABLE "Ledger"."JournalEntry" CASCADE""", _token));
        DatabaseErrors.AssertAppendOnly(error);
        Assert.Equal(2, await _db.JournalLines.IgnoreQueryFilters().CountAsync(_token));
        Assert.Equal("Sample", await _db.EntrySeals.IgnoreQueryFilters().Select(s => s.Content).SingleAsync(_token));
    }

    [Fact]
    public async Task An_entry_dated_outside_its_year_is_refused()
    {
        await InsertEntryAsync(1, Start, (_ownerFund, 100, 0), (_ownerFund, 0, 100));
        await InsertEntryAsync(2, End, (_ownerFund, 100, 0), (_ownerFund, 0, 100));

        foreach (var date in new[] { Start.AddDays(-1), End.AddDays(1) })
        {
            DatabaseErrors.AssertRule(
                await Assert.ThrowsAnyAsync<DbException>(() => InsertEntryAsync(3, date, (_ownerFund, 100, 0), (_ownerFund, 0, 100))), "CK_JournalEntry_OpenYear");
        }
    }

    [Fact]
    public async Task Nothing_is_added_to_a_closed_year()
    {
        var entry = await InsertEntryAsync(1, Start, (_ownerFund, 100, 0), (_ownerFund, 0, 100));
        await _db.Database.ExecuteSqlAsync($"""
            UPDATE "Ledger"."FiscalYear" SET "Status" = 'Closed', "ClosedAt" = {Moment}, "ClosedByUserId" = {_user}
            """, _token);

        var newEntry = await Assert.ThrowsAnyAsync<DbException>(() => InsertEntryAsync(2, Start, (_ownerFund, 100, 0), (_ownerFund, 0, 100)));
        var newLine = await Assert.ThrowsAnyAsync<DbException>(() => InsertLineAsync(entry, _ownerFund, 100, 0));
        var newSeal = await Assert.ThrowsAnyAsync<DbException>(() => InsertSealAsync(entry, 1));

        DatabaseErrors.AssertRule(newEntry, "CK_JournalEntry_OpenYear");
        DatabaseErrors.AssertRule(newLine, "CK_JournalEntry_OpenYear");
        DatabaseErrors.AssertRule(newSeal, "CK_JournalEntry_OpenYear");
    }

    /// <summary>SQL Server has no deferred triggers, so there the posting service alone keeps this rule
    /// (docs/database/README.md, "Engine equivalents").</summary>
    [Fact]
    [Trait("AC", "R-0007.AC-1")]
    public async Task An_entry_without_lines_or_with_an_unbalanced_fund_is_refused_at_commit()
    {
        Assert.SkipWhen(database.OnSqlServer, "PostgreSQL only: SQL Server cannot defer a trigger to the commit.");

        var unbalanced = await Assert.ThrowsAnyAsync<DbException>(() => InsertEntryAsync(1, Start, (_ownerFund, 100, 0), (_reserveFund, 0, 100)));
        var empty = await Assert.ThrowsAnyAsync<DbException>(() => InsertEntryAsync(1, Start));
        await InsertEntryAsync(1, Start, (_ownerFund, 100, 0), (_ownerFund, 0, 60), (_ownerFund, 0, 40), (_reserveFund, 5, 0), (_reserveFund, 0, 5));
        var added = await Assert.ThrowsAnyAsync<DbException>(async () => await InsertLineAsync(await EntryIdAsync(1), _ownerFund, 100, 0));

        Assert.All([unbalanced, empty, added], e => DatabaseErrors.AssertRule(e, "CK_JournalEntry_FundBalance"));
        Assert.Equal(5, await _db.JournalLines.IgnoreQueryFilters().CountAsync(_token));
    }

    [Fact]
    public async Task A_line_is_either_a_debit_or_a_credit()
    {
        foreach (var (debit, credit) in new (long, long)[] { (0, 0), (5, 5), (-5, 0), (0, -5) })
        {
            var error = await Assert.ThrowsAnyAsync<DbException>(() => InsertEntryAsync(1, Start, (_ownerFund, debit, credit)));
            Assert.Contains("CK_JournalLine_DebitXorCredit", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Numbers_are_unique_within_a_year()
    {
        await InsertEntryAsync(1, Start, (_ownerFund, 100, 0), (_ownerFund, 0, 100));

        var error = await Assert.ThrowsAnyAsync<DbException>(() => InsertEntryAsync(1, End, (_ownerFund, 100, 0), (_ownerFund, 0, 100)));

        Assert.Contains("IX_JournalEntry_Number", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_entry_is_reversed_once()
    {
        var entry = await InsertEntryAsync(1, Start, (_ownerFund, 100, 0), (_ownerFund, 0, 100));
        await InsertEntryAsync(2, Start, entry, (_ownerFund, 0, 100), (_ownerFund, 100, 0));

        var error = await Assert.ThrowsAnyAsync<DbException>(() => InsertEntryAsync(3, Start, entry, (_ownerFund, 0, 100), (_ownerFund, 100, 0)));

        Assert.Contains("IX_JournalEntry_ReversesEntryId", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_fiscal_years_of_a_building_never_overlap()
    {
        await InsertYearAsync(_tenant, End.AddDays(1), End.AddDays(365));
        await InsertYearAsync(await InsertTenantAsync("tower-b"), Start, End);

        var error = await Assert.ThrowsAnyAsync<DbException>(() => InsertYearAsync(_tenant, Start.AddDays(-10), Start));

        DatabaseErrors.AssertOverlap(error, "EX_FiscalYear_NoOverlap");
    }

    [Fact]
    public async Task An_entry_never_refers_to_the_year_of_another_building()
    {
        var other = await InsertTenantAsync("tower-b");

        var error = await Assert.ThrowsAnyAsync<DbException>(() => _db.Database.ExecuteSqlAsync($"""
            INSERT INTO "Ledger"."JournalEntry" ("TenantId", "FiscalYearId", "Number", "EntryDate", "Kind", "Description", "PostedAt")
            VALUES ({other}, {_year}, 1, {Start}, 'Adjusting', 'Sample', {Moment})
            """, _token));

        Assert.Contains("FK_JournalEntry_FiscalYear", error.Message, StringComparison.Ordinal);
    }

    private Task<long> InsertEntryAsync(long number, DateOnly date, params (long Fund, long Debit, long Credit)[] lines) =>
        InsertEntryAsync(number, date, null, lines);

    /// <summary>An entry and its lines in one transaction, as the posting service writes them.</summary>
    private async Task<long> InsertEntryAsync(long number, DateOnly date, long? reverses, params (long Fund, long Debit, long Credit)[] lines) =>
        await _db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(_token);
            await _db.Database.ExecuteSqlAsync($"""
                INSERT INTO "Ledger"."JournalEntry" ("TenantId", "FiscalYearId", "Number", "EntryDate", "Kind", "Description", "ReversesEntryId", "PostedAt")
                VALUES ({_tenant}, {_year}, {number}, {date}, {(reverses is null ? "Adjusting" : "Reversal")}, 'Sample', {reverses}, {Moment})
                """, _token);
            var entry = await EntryIdAsync(number);
            foreach (var (fund, debit, credit) in lines)
            {
                await InsertLineAsync(entry, fund, debit, credit);
            }

            await transaction.CommitAsync(_token);
            return entry;
        });

    private Task<int> InsertLineAsync(long entry, long fund, long debit, long credit) => _db.Database.ExecuteSqlAsync($"""
        INSERT INTO "Ledger"."JournalLine" ("TenantId", "JournalEntryId", "AccountId", "FundId", "Debit", "Credit")
        VALUES ({_tenant}, {entry}, {_account}, {fund}, {debit}, {credit})
        """, _token);

    private Task<int> InsertSealAsync(long entry, long number) => _db.Database.ExecuteSqlAsync($"""
        INSERT INTO "Ledger"."EntrySeal" ("JournalEntryId", "TenantId", "FiscalYearId", "Number", "Format", "KeyId", "Content", "Signature")
        VALUES ({entry}, {_tenant}, {_year}, {number}, 1, 'sample', 'Sample', 'sample')
        """, _token);

    private async Task<long> InsertYearAsync(long tenant, DateOnly start, DateOnly end)
    {
        await _db.Database.ExecuteSqlAsync($"""
            INSERT INTO "Ledger"."FiscalYear" ("TenantId", "StartDate", "EndDate", "Status", "CreatedAt") VALUES ({tenant}, {start}, {end}, 'Open', {Moment})
            """, _token);
        return await IdAsync($"""SELECT "Id" AS "Value" FROM "Ledger"."FiscalYear" WHERE "TenantId" = {tenant} AND "StartDate" = {start}""");
    }

    private async Task<long> InsertTenantAsync(string route)
    {
        await _db.Database.ExecuteSqlAsync($"""
            INSERT INTO "Tenancy"."Tenant" ("Route", "Status", "CreatedAt") VALUES ({route}, 'Active', {Moment})
            """, _token);
        return await IdAsync($"""SELECT "Id" AS "Value" FROM "Tenancy"."Tenant" WHERE "Route" = {route}""");
    }

    private Task<long> EntryIdAsync(long number) => IdAsync($"""SELECT "Id" AS "Value" FROM "Ledger"."JournalEntry" WHERE "Number" = {number}""");

    private Task<long> IdAsync(FormattableString sql) => _db.Database.SqlQuery<long>(sql).SingleAsync(_token);
}
