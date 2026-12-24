using BuildingHub.Application.Common;
using BuildingHub.Application.Ledger;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BuildingHub.Domain.Ledger.JournalLineDraft;

namespace BuildingHub.Integration.Tests.Ledger;

/// <summary>Posting to the ledger of the sample building through <see cref="LedgerPostingService"/> (R-0007), on both
/// engines. The building's go-live date is 1 Farvardin 1405, and the clock stands in 1405.</summary>
public sealed class LedgerPostingTests(DatabaseFixture database) : IAsyncLifetime
{
    // Days of the official table; the calendar itself is tested in the domain tests.
    private static readonly DateOnly Farvardin1405 = new(2026, 3, 21);
    private static readonly DateOnly Esfand29Of1402 = new(2024, 3, 19);
    private static readonly DateOnly Farvardin1Of1403 = new(2024, 3, 20);
    private static readonly DateOnly Mordad1Of1403 = new(2024, 7, 22);
    private static readonly DateOnly Esfand30Of1403 = new(2025, 3, 20);
    private static readonly DateOnly Farvardin1Of1404 = new(2025, 3, 21);
    private static readonly DateOnly Esfand29Of1404 = new(2026, 3, 20);
    private static readonly DateOnly Farvardin31Of1405 = new(2026, 4, 20);
    private static readonly DateOnly Ordibehesht1Of1405 = new(2026, 4, 21);
    private static readonly DateOnly Azar30Of1405 = new(2026, 12, 21);
    private static readonly DateOnly Esfand29Of1405 = new(2027, 3, 20);
    private static readonly DateOnly Farvardin1Of1406 = new(2027, 3, 21);
    private static readonly DateOnly Farvardin1Of1407 = new(2028, 3, 20);
    private static readonly DateOnly Farvardin1Of1450 = new(2071, 3, 21);
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private AppHost _host = null!;
    private SampleSetup _setup = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        _host.Clock.Advance(new DateTimeOffset(Azar30Of1405, new TimeOnly(8, 0), TimeSpan.Zero) - _host.Clock.GetUtcNow());
        _setup = await SetupData.RunAsync(_host);
        await SetupData.AddBankAccountAsync(_host, Farvardin1405);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_new_building_has_the_chart_the_funds_and_the_year_of_its_go_live_date()
    {
        var other = await SetupData.CreateBuildingAsync(_host, _setup.ManagerUserId, SetupData.Building("other-tower", "Other Tower"));

        await _host.WithDbAsync(async db =>
        {
            foreach (var building in new[] { _setup.BuildingId, other })
            {
                var accounts = await db.Accounts.IgnoreQueryFilters().Where(a => a.TenantId == building).ToListAsync(_token);
                var funds = await db.Funds.IgnoreQueryFilters().Where(f => f.TenantId == building).ToListAsync(_token);
                var year = await db.FiscalYears.IgnoreQueryFilters().SingleAsync(y => y.TenantId == building, _token);

                Assert.Equal(ChartOfAccounts.CreateAccounts().Select(a => (a.Code, a.NameFa)).Order(), accounts.Select(a => (a.Code, a.NameFa)).Order());
                Assert.Equal(Enum.GetValues<FundCode>(), funds.Select(f => f.Code).Order());
                Assert.Equal((Farvardin1405, Esfand29Of1405, FiscalYearStatus.Open), (year.StartDate, year.EndDate, year.Status));
            }

            return 0;
        });
    }

    [Fact]
    public async Task An_entry_is_stored_with_its_number_lines_and_term()
    {
        var posted = await PostAsync(Cleaning(Farvardin1405, 1_500_000) with { Source = new JournalSource("Expense", 7) });

        var entry = await _host.WithDbAsync(db => db.JournalEntries.AsNoTracking().Include(e => e.Lines).SingleAsync(e => e.Id == posted.Value.Id, _token));
        Assert.Equal((1L, Farvardin1405, JournalEntryKind.Adjusting, "Cleaning"), (entry.Number, entry.EntryDate, entry.Kind, entry.Description));
        Assert.Equal(("Expense", (long?)7), (entry.SourceType, entry.SourceId));
        Assert.Equal(await _host.WithDbAsync(db => db.ManagementTerms.Select(t => (long?)t.Id).SingleAsync(_token)), entry.ManagementTermId);
        Assert.Equal([(1_500_000L, 0L), (0L, 1_500_000L)], entry.Lines.OrderBy(l => l.Id).Select(l => (l.Debit.Rials, l.Credit.Rials)));
    }

    [Fact]
    [Trait("AC", "R-0007.AC-1")]
    public async Task An_entry_that_does_not_balance_within_a_fund_is_refused()
    {
        var refused = await PostAsync(Entry(
            Farvardin1405, Debit("5200", FundCode.ResidentOperating, Rials(100)), Credit("1100", FundCode.Owner, Rials(100))));

        Assert.Equal("ledger.fund_unbalanced", Assert.Single(refused.Errors).Code);
        Assert.Equal(0, await _host.WithDbAsync(db => db.JournalEntries.CountAsync(_token)));
    }

    [Fact]
    [Trait("AC", "R-0007.AC-5")]
    public async Task Fifty_postings_at_once_are_numbered_1_to_50()
    {
        await Task.WhenAll(Enumerable.Range(1, 50).Select(async i => Assert.True((await PostAsync(Cleaning(Farvardin1405, i))).IsSuccess)));

        var numbers = await _host.WithDbAsync(db => db.JournalEntries.OrderBy(e => e.Number).Select(e => e.Number).ToListAsync(_token));
        Assert.Equal(Enumerable.Range(1, 50).Select(i => (long)i), numbers);
    }

    [Fact]
    public async Task A_posting_that_is_rolled_back_gives_its_number_back()
    {
        await using (var scope = await ScopeAsync())
        {
            var posting = scope.ServiceProvider.GetRequiredService<LedgerPostingService>();
            var undone = await scope.ServiceProvider.GetRequiredService<IAppDb>().InTransactionAsync<long>(
                async token =>
                {
                    Assert.Equal(1, (await posting.PostAsync(Cleaning(Farvardin1405, 100), token)).Value.Number);
                    return new DomainError("test.undone");
                },
                _token);
            Assert.False(undone.IsSuccess);
        }

        Assert.Equal(1, (await PostAsync(Cleaning(Farvardin1405, 200))).Value.Number);
    }

    [Fact]
    public async Task Posting_outside_a_transaction_is_a_programming_error()
    {
        await using var scope = await ScopeAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => scope.ServiceProvider.GetRequiredService<LedgerPostingService>().PostAsync(Cleaning(Farvardin1405, 100), _token));
    }

    [Fact]
    public async Task Unknown_and_inactive_accounts_are_refused_by_line()
    {
        await _host.WithDbAsync(db => db.Accounts.Where(a => a.Code == "5400").ExecuteUpdateAsync(s => s.SetProperty(a => a.IsActive, false), _token));

        var refused = await PostAsync(Entry(
            Farvardin1405, Debit("5400", FundCode.Owner, Rials(100)), Credit("9999", FundCode.Owner, Rials(100))));

        Assert.Equal(
            [new DomainError("ledger.account_inactive", "lines[0].accountCode"), new DomainError("validation.unknown_reference", "lines[1].accountCode")],
            refused.Errors);
    }

    [Fact]
    public async Task Nothing_is_posted_in_a_closed_year()
    {
        await _host.WithDbAsync(db => db.FiscalYears.ExecuteUpdateAsync(
            s => s.SetProperty(y => y.Status, FiscalYearStatus.Closed).SetProperty(y => y.ClosedAt, _host.Clock.GetUtcNow()).SetProperty(y => y.ClosedByUserId, _setup.ManagerUserId),
            _token));

        var refused = await PostAsync(Cleaning(Farvardin1405, 100));

        Assert.Equal("ledger.period_closed", Assert.Single(refused.Errors).Code);
    }

    [Fact]
    public async Task The_next_year_starts_by_itself_with_its_own_numbers()
    {
        var next = Farvardin1Of1406;
        await PostAsync(Cleaning(Farvardin1405, 100));

        // At once: one of them opens the year, the others find it.
        var posted = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => PostAsync(Cleaning(next, 100))));

        Assert.Equal(Enumerable.Range(1, 10).Select(i => (long)i), posted.Select(p => p.Value.Number).Order());
        Assert.Equal([Farvardin1405, next], await YearStartsAsync());
    }

    [Fact]
    public async Task Dates_beyond_the_next_year_or_before_the_go_live_year_have_no_fiscal_year()
    {
        foreach (var date in new[] { Farvardin1Of1407, Farvardin1Of1450, Esfand29Of1404, DateOnly.MinValue, DateOnly.MaxValue })
        {
            Assert.Equal("ledger.no_fiscal_year", Assert.Single((await PostAsync(Cleaning(date, 100))).Errors).Code);
        }

        Assert.Equal([Farvardin1405], await YearStartsAsync());
    }

    [Fact]
    public async Task Years_reach_back_to_a_go_live_date_moved_earlier()
    {
        await _host.WithDbAsync(db => db.Buildings.ExecuteUpdateAsync(s => s.SetProperty(b => b.GoLiveDate, Mordad1Of1403), _token));

        Assert.True((await PostAsync(Cleaning(Esfand30Of1403, 100))).IsSuccess);
        Assert.Equal("ledger.no_fiscal_year", Assert.Single((await PostAsync(Cleaning(Esfand29Of1402, 100))).Errors).Code);

        Assert.Equal([Farvardin1Of1403, Farvardin1Of1404, Farvardin1405], await YearStartsAsync());
    }

    [Fact]
    public async Task The_trial_balance_sums_accounts_per_fund_within_the_period_and_is_zero_per_fund()
    {
        await PostAsync(Cleaning(Farvardin1405, 100));
        await PostAsync(Cleaning(Farvardin31Of1405, 50));
        await PostAsync(Cleaning(Ordibehesht1Of1405, 7));
        await PostAsync(Entry(
            Farvardin1405,
            Debit("1100", FundCode.ResidentOperating, Rials(1_000)), Credit("4600", FundCode.ResidentOperating, Rials(1_000)),
            Debit("1100", FundCode.Reserve, Rials(300)), Credit("4400", FundCode.Reserve, Rials(300))));

        await using var scope = await ScopeAsync();
        var balances = scope.ServiceProvider.GetRequiredService<TrialBalances>();
        var month = await balances.GetAsync(new DateRange(Farvardin1405, Farvardin31Of1405), _token);
        var year = await balances.GetAsync(new DateRange(Farvardin1405, Esfand29Of1405), _token);

        Assert.Equal(
            [
                ("1100", FundCode.ResidentOperating, 1_000L, 150L),
                ("1100", FundCode.Reserve, 300L, 0L),
                ("4400", FundCode.Reserve, 0L, 300L),
                ("4600", FundCode.ResidentOperating, 0L, 1_000L),
                ("5200", FundCode.ResidentOperating, 150L, 0L),
            ],
            month.Rows.Select(r => (r.AccountCode, r.Fund, r.Debit.Rials, r.Credit.Rials)));
        Assert.Equal(157, year.Rows.Single(r => r.AccountCode == "5200").Balance.Rials);
        Assert.All(Enum.GetValues<FundCode>(), f => Assert.Equal((Money.Zero, Money.Zero), (month.BalanceOf(f), year.BalanceOf(f))));
    }

    private async Task<Result<JournalEntry>> PostAsync(JournalEntryDraft draft)
    {
        await using var scope = await ScopeAsync();
        var posting = scope.ServiceProvider.GetRequiredService<LedgerPostingService>();
        return await scope.ServiceProvider.GetRequiredService<IAppDb>().InTransactionAsync(token => posting.PostAsync(draft, token), _token);
    }

    private async Task<AsyncServiceScope> ScopeAsync()
    {
        var scope = _host.Factory.Services.CreateAsyncScope();
        await AppHost.EnterSampleBuildingAsync(scope.ServiceProvider);
        return scope;
    }

    private Task<List<DateOnly>> YearStartsAsync() =>
        _host.WithDbAsync(db => db.FiscalYears.OrderBy(y => y.StartDate).Select(y => y.StartDate).ToListAsync(_token));

    private static JournalEntryDraft Cleaning(DateOnly date, long rials) => Entry(
        date, Debit("5200", FundCode.ResidentOperating, Rials(rials)), Credit("1100", FundCode.ResidentOperating, Rials(rials)));

    private static JournalEntryDraft Entry(DateOnly date, params JournalLineDraft[] lines) => new(date, JournalEntryKind.Adjusting, "Cleaning", lines);

    private static Money Rials(long rials) => Money.FromRials(rials);
}
