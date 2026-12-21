using System.Net;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Integration.Tests.Infrastructure;
using static BuildingHub.Integration.Tests.Ledger.LedgerData;

namespace BuildingHub.Integration.Tests.Ledger;

/// <summary>The chart of accounts through the API (R-0007 FR-1).</summary>
public sealed class LedgerAccountTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Accounts = Root + "/accounts";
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
    public async Task The_manager_adds_renames_deactivates_and_activates_an_account()
    {
        var added = await _manager.PostOkAsync<AccountItem>(Accounts, new AddAccountRequest(AccountType.OperationalExpense, "5410", "باغبانی", "Gardening"));
        Assert.Equal(("5410", false, true, (long?)0), (added.Code, added.IsSystem, added.IsActive, added.Balance));
        await AssertFieldsAsync(
            await _manager.PostAsync(Accounts, new AddAccountRequest(AccountType.OperationalExpense, "5410", "دیگر", "Other")), "code: ledger.account_code_taken");
        await AssertFieldsAsync(
            await _manager.PostAsync(Accounts, new AddAccountRequest(AccountType.Asset, "5411", "", "Other")), "code: validation.invalid_format", "nameFa: validation.required");

        var renamed = await _manager.PostOkAsync<AccountItem>($"{Accounts}/{added.Id}/rename", new RenameAccountRequest("فضای سبز", "Green space"));
        Assert.Equal("Green space", renamed.NameEn);

        Assert.False((await _manager.PostOkAsync<AccountItem>($"{Accounts}/{added.Id}/deactivate", null)).IsActive);
        await AssertFieldsAsync(
            await _manager.PostAsync(Root + "/entries", Expense(Today, 100, "5410"), idempotencyKey: Guid.NewGuid()), "lines[0].accountCode: ledger.account_inactive");
        Assert.True((await _manager.PostOkAsync<AccountItem>($"{Accounts}/{added.Id}/activate", null)).IsActive);
        await PostAsync(_manager, Expense(Today, 100, "5410"));

        await AssertRefusedAsync(await _manager.PostAsync($"{Accounts}/999999/rename", new RenameAccountRequest("a", "b")), HttpStatusCode.NotFound, "http.not_found");
        foreach (var action in new[] { "added", "renamed", "deactivated", "activated" })
        {
            Assert.True(await AuditedAsync(_host, "ledger.account_" + action), action);
        }
    }

    [Fact]
    public async Task System_accounts_and_accounts_with_a_balance_stay_active()
    {
        var chart = (await _manager.GetOkAsync<AccountsResponse>(Accounts)).Items;
        var bank = chart.Single(a => a.Code == "1100");
        Assert.True(bank.IsSystem);
        await AssertRefusedAsync(await _manager.PostAsync($"{Accounts}/{bank.Id}/deactivate", null), HttpStatusCode.Conflict, "ledger.account_is_system");

        var added = await _manager.PostOkAsync<AccountItem>(Accounts, new AddAccountRequest(AccountType.OperationalExpense, "5410", "باغبانی", "Gardening"));
        await PostAsync(_manager, Expense(Today, 100, "5410", FundCode.Owner));
        await PostAsync(_manager, new PostAdjustingEntryRequest(
            Today, "Other fund", [new AdjustingLine("1100", FundCode.Reserve, 100, 0), new AdjustingLine("5410", FundCode.Reserve, 0, 100)]));

        // The funds cancel out in total, but each still has a balance.
        await AssertRefusedAsync(await _manager.PostAsync($"{Accounts}/{added.Id}/deactivate", null), HttpStatusCode.Conflict, "ledger.account_has_balance");
    }

    [Fact]
    public async Task Balances_are_on_the_normal_side_and_yearly_accounts_start_at_zero_each_year()
    {
        await PostAsync(_manager, Income(Bahman10Of1403, 1_000));
        await PostAsync(_manager, Expense(Bahman10Of1403, 400));
        await PostAsync(_manager, Expense(Today, 50));
        var year1403 = await YearIdAsync(_manager, "1403");

        var now = await _manager.GetOkAsync<AccountsResponse>(Accounts);
        Assert.Equal((First1405, Last1405, Today), (now.YearStart, now.YearEnd, now.AsOf));
        Assert.Equal((550L, 0L, 50L), Balances(now));

        var before = await _manager.GetOkAsync<AccountsResponse>($"{Accounts}?fiscalYearId={year1403}");
        Assert.Equal(Last1403, before.AsOf);
        Assert.Equal((600L, 1_000L, 400L), Balances(before));

        // Closing empties the accounts, and the closed year still shows what they held.
        await CloseAsync(_host, _manager, year1403);
        Assert.Equal((600L, 1_000L, 400L), Balances(await _manager.GetOkAsync<AccountsResponse>($"{Accounts}?fiscalYearId={year1403}")));
        Assert.Equal(600L, (await _manager.GetOkAsync<AccountsResponse>(Accounts)).Items.Single(a => a.Code == "3200").Balance);
        await AssertRefusedAsync(await _manager.GetAsync($"{Accounts}?fiscalYearId=999999"), HttpStatusCode.NotFound, "http.not_found");

        static (long?, long?, long?) Balances(AccountsResponse chart) => (Of(chart, "1100"), Of(chart, "4600"), Of(chart, "5200"));
        static long? Of(AccountsResponse chart, string code) => chart.Items.Single(a => a.Code == code).Balance;
    }
}
