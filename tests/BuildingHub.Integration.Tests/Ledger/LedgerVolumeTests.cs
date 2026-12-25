using System.Diagnostics;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.System;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.Treasury;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static BuildingHub.Integration.Tests.Ledger.LedgerData;
using FundCode = BuildingHub.Domain.Ledger.FundCode;
using JournalEntryKind = BuildingHub.Domain.Ledger.JournalEntryKind;

namespace BuildingHub.Integration.Tests.Ledger;

/// <summary>The nightly consistency job, and the ledger of a large building (R-0007 NFR-1, NFR-2).</summary>
public sealed class LedgerVolumeTests(DatabaseFixture database) : IAsyncLifetime
{
    // 1401/01/01 of the official table.
    private static readonly DateOnly First1401 = new(2022, 3, 21);
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private AppHost _host = null!;
    private ApiClient _manager = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await StartAsync(database);
        _manager = await ManagerAsync(_host);
    }

    public async ValueTask DisposeAsync()
    {
        _manager.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task The_nightly_job_counts_a_building_whose_ledger_was_changed_around_the_rules()
    {
        await PostAsync(_manager, Expense(Today, 100));
        Assert.Equal((1, 0), await CheckAsync());

        await SkipNumberAsync(1);
        Assert.Equal((1, 1), await CheckAsync());
        await SkipNumberAsync(-1);

        // A bank account marked as replaced while it still holds money (R-0029 AC-8).
        await CloseBankAsync(Today);
        Assert.Equal((1, 1), await CheckAsync());
        await CloseBankAsync(null);

        async Task<(int Processed, int Failed)> CheckAsync()
        {
            using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
            var run = await admin.PostOkAsync<JobRunItem>("system/jobs/LedgerConsistency/run", null);
            return (run.Processed, run.Failed);
        }

        Task<int> CloseBankAsync(DateOnly? day) => _host.WithDbAsync(db =>
            db.Database.ExecuteSqlAsync($"""UPDATE "Treasury"."MoneyAccount" SET "ActiveTo" = {day} WHERE "Kind" = 'Bank'""", _token));

        Task<int> SkipNumberAsync(int by) => _host.WithDbAsync(db =>
            db.Database.ExecuteSqlAsync($"""UPDATE "Ledger"."EntryNumberCounter" SET "NextNumber" = "NextNumber" + {by}""", _token));
    }

    [Fact]
    [Trait("NFR", "R-0007.NFR-2")]
    public async Task The_trial_balance_of_five_years_and_a_hundred_apartments_takes_under_two_seconds()
    {
        await _host.WithDbAsync(db => db.Buildings.ExecuteUpdateAsync(s => s.SetProperty(b => b.GoLiveDate, First1401), _token));
        await PostAsync(_manager, Expense(First1401, 1_000));
        var lines = await SeedAsync();
        Assert.True(lines >= 48_000, $"{lines} lines");
        var path = $"{Root}/trial-balance?from={First1401:yyyy-MM-dd}&to={Last1405:yyyy-MM-dd}";
        await _manager.GetOkAsync<TrialBalanceResponse>(path);

        var watch = Stopwatch.StartNew();
        var balance = await _manager.GetOkAsync<TrialBalanceResponse>(path);
        watch.Stop();

        TestContext.Current.SendDiagnosticMessage($"Trial balance of {lines} lines: {watch.ElapsedMilliseconds} ms");
        Assert.Equal(balance.Items.Sum(i => i.Debit), balance.Items.Sum(i => i.Credit));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"{watch.Elapsed}");
    }

    /// <summary>For each month of five years: two charges of every apartment, both paid because the seed makes no
    /// debts, and 20 expenses. The entries of the first month are copied to the others in the database, which checks every
    /// copy like any entry.</summary>
    private Task<int> SeedAsync() => _host.WithDbAsync(async db =>
    {
        var accounts = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Code, a => a.Id, _token);
        var funds = await db.Funds.AsNoTracking().ToDictionaryAsync(f => f.Code, f => f.Id, _token);
        var money = await db.MoneyAccounts.AsNoTracking().ToDictionaryAsync(a => a.Kind.LedgerAccount(), a => a.Id, _token);
        var years = await db.FiscalYears.AsNoTracking().OrderBy(y => y.StartDate).ToListAsync(_token);
        var first = years[0].Id;
        var next = 2L; // Number 1 is the entry that opened the years.
        for (var apartment = 0; apartment < 100; apartment++)
        {
            Add(JournalEntryKind.Charge, "1200", "4100", FundCode.ResidentOperating, 5_000_000);
            Add(JournalEntryKind.Charge, "1200", "4300", FundCode.Owner, 2_000_000);
            Add(JournalEntryKind.Payment, "1100", "1200", FundCode.ResidentOperating, 5_000_000);
            Add(JournalEntryKind.Payment, "1100", "1200", FundCode.Owner, 2_000_000);
        }

        for (var expense = 0; expense < 20; expense++)
        {
            Add(JournalEntryKind.Expense, "5200", "1100", FundCode.ResidentOperating, 1_000_000);
        }

        await db.SaveChangesAsync(_token);
        var perMonth = next - 2;
        foreach (var year in years)
        {
            var isFirst = year.Id == first;
            for (var month = isFirst ? 1 : 0; month < 12; month++)
            {
                var date = year.StartDate.AddMonths(month);
                var shift = (month * perMonth) - (isFirst ? 0 : 1);
                await using var transaction = await db.Database.BeginTransactionAsync(_token);
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO "Ledger"."JournalEntry" ("TenantId", "FiscalYearId", "Number", "EntryDate", "Kind", "Description", "PostedAt")
                    SELECT "TenantId", {year.Id}, "Number" + {shift}, {date}, "Kind", "Description", "PostedAt"
                    FROM "Ledger"."JournalEntry" WHERE "FiscalYearId" = {first} AND "Number" BETWEEN 2 AND {perMonth + 1}
                    """, _token);
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO "Ledger"."JournalLine" ("TenantId", "JournalEntryId", "AccountId", "FundId", "Debit", "Credit", "MoneyAccountId")
                    SELECT l."TenantId", copy."Id", l."AccountId", l."FundId", l."Debit", l."Credit", l."MoneyAccountId"
                    FROM "Ledger"."JournalLine" l
                    JOIN "Ledger"."JournalEntry" source ON source."Id" = l."JournalEntryId"
                    JOIN "Ledger"."JournalEntry" copy ON copy."FiscalYearId" = {year.Id} AND copy."Number" = source."Number" + {shift}
                    WHERE source."FiscalYearId" = {first} AND source."Number" BETWEEN 2 AND {perMonth + 1}
                    """, _token);
                await transaction.CommitAsync(_token);
            }

            var nextNumber = (12 * perMonth) + (isFirst ? 2 : 1);
            await db.Database.ExecuteSqlAsync($"""UPDATE "Ledger"."EntryNumberCounter" SET "NextNumber" = {nextNumber} WHERE "FiscalYearId" = {year.Id}""", _token);
        }

        return await db.JournalLines.CountAsync(_token);

        void Add(JournalEntryKind kind, string debit, string credit, FundCode fund, long rials) => db.JournalEntries.Add(JournalEntry.Post(
            new JournalEntryDraft(First1401, kind, "Seeded", [JournalLineDraft.Debit(debit, fund, Money.FromRials(rials)), JournalLineDraft.Credit(credit, fund, Money.FromRials(rials))]),
            first, next++, accounts, funds, money, _host.Clock.GetUtcNow(), null, null));
    });
}
