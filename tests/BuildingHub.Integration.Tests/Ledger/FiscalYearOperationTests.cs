using System.Net;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static BuildingHub.Integration.Tests.Ledger.LedgerData;

namespace BuildingHub.Integration.Tests.Ledger;

/// <summary>Closing, reopening and moving fiscal years through the API (R-0007 FR-5, FR-7).</summary>
public sealed class FiscalYearOperationTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Years = Root + "/fiscal-years";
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
    [Trait("AC", "R-0007.AC-4")]
    public async Task A_closed_year_moves_its_result_to_the_fund_balances_and_refuses_entries()
    {
        await PostAsync(_manager, Income(Bahman10Of1403, 1_000));
        await PostAsync(_manager, Expense(Bahman10Of1403, 400));
        await PostAsync(_manager, Expense(Bahman10Of1403, 70, fund: FundCode.Owner));
        var year = await YearIdAsync(_manager, "1403");

        var closed = await CloseAsync(_host, _manager, year);

        Assert.Equal(("1403", FiscalYearStatus.Closed), (closed.Label, closed.Status));
        Assert.Equal([4L, 5L], closed.EntryNumbers);
        var entries = await EntriesAsync("kind=YearClose");
        Assert.All(entries, e => Assert.Equal((Last1403, "1403", 0), (e.Date, e.Description, e.Reverses is null ? 0 : 1)));
        var resident = await _manager.GetOkAsync<JournalEntryDetails>($"{Root}/entries/{entries.Single(e => e.Number == 5).Id}");
        Assert.Equal(
            [("4600", 1_000L, 0L), ("5200", 0L, 400L), ("3200", 0L, 600L)],
            resident.Lines.Select(l => (l.AccountCode, l.Debit, l.Credit)));
        Assert.False(resident.CanReverse);
        await AssertRefusedAsync(
            await _manager.PostAsync($"{Root}/entries/{resident.Id}/reverse", new ReverseEntryRequest(Today, "No"), idempotencyKey: Guid.NewGuid()),
            HttpStatusCode.Conflict,
            "ledger.entry_not_reversible");

        await AssertRefusedAsync(
            await _manager.PostAsync(Root + "/entries", Expense(Bahman10Of1403, 10), idempotencyKey: Guid.NewGuid()), HttpStatusCode.Conflict, "ledger.period_closed");
        Assert.True(await AuditedAsync(_host, "ledger.year_closed"));
    }

    [Fact]
    public async Task Years_close_in_order_after_they_end_with_a_totp_code()
    {
        await PostAsync(_manager, Expense(Bahman10Of1403, 10));
        var list = await _manager.GetOkAsync<FiscalYearsResponse>(Years);
        Assert.Equal(["1405", "1404", "1403"], list.Items.Select(y => y.Label));
        Assert.Equal([false, false, true], list.Items.Select(y => y.CanClose));
        Assert.Equal((true, 0, 1), (list.Items[0].IsCurrent, list.Items[0].EntryCount, list.Items[2].EntryCount));
        Assert.Equal((new FiscalYearStart(1, 1), (PlannedFiscalYearStart?)null), (list.Start, list.PlannedStart));
        var (y1403, y1404, y1405) = (list.Items[2].Id, list.Items[1].Id, list.Items[0].Id);

        await AssertRefusedAsync(await CloseRawAsync(y1405), HttpStatusCode.Conflict, "ledger.year_not_ended");
        await AssertRefusedAsync(await CloseRawAsync(y1404), HttpStatusCode.Conflict, "ledger.year_order");
        await AssertRefusedAsync(await CloseRawAsync(999_999), HttpStatusCode.NotFound, "http.not_found");
        await AssertFieldsAsync(await CloseRawAsync(y1403, ""), "totpCode: validation.required");
        await AssertFieldsAsync(await CloseRawAsync(y1403, "not-a-code"), "totpCode: access.totp_invalid");
        Assert.True(await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().AnyAsync(e => e.Action == "access.totp_failed")));

        await CloseAsync(_host, _manager, y1403!.Value);
        await AssertRefusedAsync(await CloseRawAsync(y1403), HttpStatusCode.Conflict, "ledger.period_closed");

        // A year without income or expenses closes without entries.
        Assert.Empty((await CloseAsync(_host, _manager, y1404!.Value)).EntryNumbers);
        Assert.Equal([false, true, false], (await _manager.GetOkAsync<FiscalYearsResponse>(Years)).Items.Select(y => y.CanReopen));
        await AssertRefusedAsync(await ReopenRawAsync(y1403), HttpStatusCode.Conflict, "ledger.year_order");
        await AssertRefusedAsync(await ReopenRawAsync(y1405), HttpStatusCode.Conflict, "ledger.year_not_closed");
    }

    [Fact]
    public async Task A_reopened_year_takes_corrections_and_closes_again_even_with_an_account_out_of_use()
    {
        var added = await _manager.PostOkAsync<AccountItem>(Root + "/accounts", new AddAccountRequest(AccountType.OperationalExpense, "5410", "باغبانی", "Gardening"));
        await PostAsync(_manager, Expense(Bahman10Of1403, 300, "5410"));
        var year = await YearIdAsync(_manager, "1403");
        await CloseAsync(_host, _manager, year);

        // No open year has a balance in it any more.
        await _manager.PostOkAsync<AccountItem>($"{Root}/accounts/{added.Id}/deactivate", null);

        await AssertFieldsAsync(await _manager.PostAsync($"{Years}/{year}/reopen", new ReopenFiscalYearRequest(" ", Code), idempotencyKey: Guid.NewGuid()), "reason: validation.required");
        var reopened = await _manager.PostOkAsync<FiscalYearClosingResponse>($"{Years}/{year}/reopen", new ReopenFiscalYearRequest("A late bill", Code), Guid.NewGuid());
        Assert.Equal(FiscalYearStatus.Open, reopened.Status);
        Assert.Equal([3L], reopened.EntryNumbers);
        var reversal = Assert.Single(await EntriesAsync("kind=Reversal"));
        Assert.Equal((Last1403, "A late bill", (long?)2), (reversal.Date, reversal.Description, reversal.Reverses?.Number));

        await PostAsync(_manager, Expense(Bahman10Of1403, 25));
        Assert.Equal([5L], (await CloseAsync(_host, _manager, year)).EntryNumbers);
        var last = (await EntriesAsync("kind=YearClose")).Single(e => e.Number == 5);
        Assert.Equal((325L, false), (last.Amount, last.IsReversed));
        Assert.True(await AuditedAsync(_host, "ledger.year_reopened"));
    }

    [Fact]
    public async Task Entries_racing_with_closing_are_either_in_the_closed_result_or_refused()
    {
        await PostAsync(_manager, Expense(Bahman10Of1403, 10));
        var year = await YearIdAsync(_manager, "1403");
        var code = Code;

        var posts = Enumerable.Range(0, 8).Select(_ => _manager.PostAsync(Root + "/entries", Expense(Bahman10Of1403, 10), idempotencyKey: Guid.NewGuid())).ToList();
        var close = _manager.PostAsync($"{Years}/{year}/close", new CloseFiscalYearRequest(code), idempotencyKey: Guid.NewGuid());
        var answers = await Task.WhenAll(posts);
        using var closed = await close;

        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        Assert.All(answers, a => Assert.Contains(a.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
        var total = 10L * (1 + answers.Count(a => a.IsSuccessStatusCode));
        Assert.Equal(total, Assert.Single(await EntriesAsync("kind=YearClose")).Amount);
    }

    [Fact]
    public async Task A_new_start_day_begins_with_a_gap_filler_period()
    {
        await AssertRefusedAsync(await _manager.PostAsync(Years + "/start", new ChangeFiscalYearStartRequest(1, 1)), HttpStatusCode.Conflict, "ledger.start_unchanged");
        await AssertRefusedAsync(await _manager.PostAsync(Years + "/start/cancel", null), HttpStatusCode.Conflict, "ledger.no_planned_change");
        await AssertFieldsAsync(await _manager.PostAsync(Years + "/start", new ChangeFiscalYearStartRequest(13, 30)), "month: validation.out_of_range", "day: validation.out_of_range");

        // From 1 Mehr on: 1406 is cut to Farvardin to Shahrivar.
        var mehr1406 = new DateOnly(2027, 9, 23);
        var planned = await _manager.PostOkAsync<FiscalYearsResponse>(Years + "/start", new ChangeFiscalYearStartRequest(7, 1));
        Assert.Equal((new FiscalYearStart(1, 1), new PlannedFiscalYearStart(7, 1, First1406, mehr1406)), (planned.Start, planned.PlannedStart));
        Assert.Equal(["1406-1407", "1406", "1405", "1404", "1403"], planned.Items.Select(y => y.Label));
        Assert.Equal([(true, FiscalYearStatus.Planned, (long?)null), (false, FiscalYearStatus.Open, planned.Items[2].Id)], planned.Items.Skip(1).Take(2).Select(y => (y.IsGap, y.Status, y.Id)));

        Assert.Null((await _manager.PostOkAsync<FiscalYearsResponse>(Years + "/start/cancel", null)).PlannedStart);
        await _manager.PostOkAsync<FiscalYearsResponse>(Years + "/start", new ChangeFiscalYearStartRequest(7, 1));

        // An entry opens the gap-filler period; the years before it keep their own start.
        await PostAsync(_manager, Expense(First1406, 10));
        await PostAsync(_manager, Expense(Bahman10Of1403, 10));
        var opened = await _manager.GetOkAsync<FiscalYearsResponse>(Years);
        Assert.Equal((new FiscalYearStart(7, 1), (PlannedFiscalYearStart?)null), (opened.Start, opened.PlannedStart));
        Assert.Equal(
            [("1406", First1406, mehr1406.AddDays(-1), true), ("1405", First1405, Last1405, false), ("1404", First1404, Last1404, false), ("1403", First1403, Last1403, false)],
            opened.Items.Select(y => (y.Label, y.StartDate, y.EndDate, y.IsGap)));
        Assert.True(await AuditedAsync(_host, "ledger.year_start_changed"));
        Assert.True(await AuditedAsync(_host, "ledger.year_start_change_cancelled"));
    }

    private string Code => StaffAccounts.TotpCode(_host, "manager");

    private Task<HttpResponseMessage> CloseRawAsync(long? year, string? code = null) =>
        _manager.PostAsync($"{Years}/{year}/close", new CloseFiscalYearRequest(code ?? Code), idempotencyKey: Guid.NewGuid());

    private Task<HttpResponseMessage> ReopenRawAsync(long? year) =>
        _manager.PostAsync($"{Years}/{year}/reopen", new ReopenFiscalYearRequest("Reason", Code), idempotencyKey: Guid.NewGuid());

    private async Task<IReadOnlyList<JournalEntryItem>> EntriesAsync(string filter) =>
        (await _manager.GetOkAsync<Contracts.Common.PagedList<JournalEntryItem>>($"{Root}/entries?{filter}")).Items;
}
