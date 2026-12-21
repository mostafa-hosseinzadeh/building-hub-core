using System.Net;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static BuildingHub.Integration.Tests.Ledger.LedgerData;

namespace BuildingHub.Integration.Tests.Ledger;

/// <summary>The journal, adjusting entries, reversals and the trial balance through the API (R-0007 FR-3, FR-6, FR-9),
/// and the <c>Idempotency-Key</c> of financial POSTs (ADR 0010).</summary>
public sealed class JournalTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Entries = Root + "/entries";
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
    [Trait("AC", "R-0007.AC-2")]
    public async Task A_reversal_leaves_both_entries_in_the_journal_linked()
    {
        var entry = await PostAsync(_manager, Expense(First1405, 500));
        Assert.Equal((1L, "1405", JournalEntryKind.Adjusting, "Cleaning", "Sample Manager", true), (entry.Number, entry.FiscalYearLabel, entry.Kind, entry.Description, entry.PostedBy, entry.CanReverse));

        await AssertFieldsAsync(await ReverseRawAsync(entry.Id, First1405.AddDays(-1), "Wrong"), "date: validation.out_of_range");
        await AssertFieldsAsync(await ReverseRawAsync(entry.Id, Today, ""), "reason: validation.required");
        var reversal = await _manager.PostOkAsync<JournalEntryDetails>($"{Entries}/{entry.Id}/reverse", new ReverseEntryRequest(Today, "Wrong amount"), Guid.NewGuid());

        Assert.Equal((JournalEntryKind.Reversal, "Wrong amount", Today, entry.Id, false), (reversal.Kind, reversal.Description, reversal.Date, reversal.Reverses!.Id, reversal.CanReverse));
        Assert.Equal(entry.Lines.Select(l => (l.AccountCode, l.Credit, l.Debit)), reversal.Lines.Select(l => (l.AccountCode, l.Debit, l.Credit)));
        var reversed = await _manager.GetOkAsync<JournalEntryDetails>($"{Entries}/{entry.Id}");
        Assert.Equal((reversal.Id, false), (reversed.ReversedBy!.Id, reversed.CanReverse));
        Assert.Equal([(reversal.Id, false), (entry.Id, true)], (await ListAsync("")).Items.Select(e => (e.Id, e.IsReversed)));

        await AssertRefusedAsync(await ReverseRawAsync(entry.Id, Today, "Again"), HttpStatusCode.Conflict, "ledger.already_reversed");
        await AssertRefusedAsync(await ReverseRawAsync(reversal.Id, Today, "Again"), HttpStatusCode.Conflict, "ledger.entry_not_reversible");
        await AssertRefusedAsync(await ReverseRawAsync(999_999, Today, "Again"), HttpStatusCode.NotFound, "http.not_found");
        Assert.True(await AuditedAsync(_host, "ledger.entry_posted"));
        Assert.True(await AuditedAsync(_host, "ledger.entry_reversed"));
    }

    [Fact]
    public async Task An_entry_is_reversed_once_when_two_requests_race()
    {
        var entry = await PostAsync(_manager, Expense(First1405, 500));

        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ReverseRawAsync(entry.Id, Today, "Wrong")));

        Assert.Single(answers, a => a.StatusCode == HttpStatusCode.OK);
        foreach (var refused in answers.Where(a => a.StatusCode != HttpStatusCode.OK))
        {
            await AssertRefusedAsync(refused, HttpStatusCode.Conflict, "ledger.already_reversed");
        }
    }

    [Fact]
    public async Task Wrong_lines_are_named_one_by_one()
    {
        await AssertFieldsAsync(
            await PostRawAsync(new PostAdjustingEntryRequest(Today, "Wrong", [
                new AdjustingLine("1200", FundCode.Owner, 100, 0),
                new AdjustingLine("1100", FundCode.Owner, 100, 100),
                new AdjustingLine("5200", FundCode.Owner, -5, 0),
                new AdjustingLine(null!, FundCode.Owner, 5, 0),
                new AdjustingLine("5200", (FundCode)17, 5, 0),
                null!])),
            "lines[0].accountCode: ledger.account_not_allowed",
            "lines[1].debit: validation.must_be_positive",
            "lines[2].debit: validation.must_be_positive",
            "lines[3].accountCode: validation.required",
            "lines[4].fund: validation.invalid_format",
            "lines[5].accountCode: validation.required");
        await AssertFieldsAsync(await PostRawAsync(Expense(Today, 100, reason: "")), "reason: validation.required");
        await AssertFieldsAsync(await PostRawAsync(Expense(Today, 100, "5999")), "lines[0].accountCode: validation.unknown_reference");
        await AssertRefusedAsync(
            await PostRawAsync(new PostAdjustingEntryRequest(Today, "Funds", [new AdjustingLine("5200", FundCode.Owner, 100, 0), new AdjustingLine("1100", FundCode.Reserve, 0, 100)])),
            HttpStatusCode.BadRequest,
            "ledger.fund_unbalanced");
        Assert.Equal(0, (await ListAsync("")).Total);
    }

    [Fact]
    public async Task The_journal_is_filtered_searched_and_sorted()
    {
        await PostAsync(_manager, Expense(Bahman10Of1403, 10, reason: "Old bill"));
        await PostAsync(_manager, Expense(Today, 20, reason: "Cleaning"));
        await PostAsync(_manager, Income(First1405, 30, fund: FundCode.Reserve));
        var year = await YearIdAsync(_manager, "1405");

        Assert.Equal([30L, 20L, 10L], await AmountsAsync(""));
        Assert.Equal([30L, 20L], await AmountsAsync($"fiscalYearId={year}"));
        Assert.Equal([30L], await AmountsAsync("fund=Reserve"));
        Assert.Equal([20L, 10L], await AmountsAsync("account=5200"));
        Assert.Empty(await AmountsAsync("account=5200&fund=Reserve"));
        Assert.Equal([10L], await AmountsAsync("search=bill"));
        Assert.Equal([30L], await AmountsAsync("search=%DB%B2")); // Persian 2, the number within 1405
        Assert.Equal([10L, 30L, 20L], await AmountsAsync("sort=date&dir=asc"));
        Assert.Equal([20L], await AmountsAsync("page=2&pageSize=1"));
        Assert.Empty(await AmountsAsync("kind=Charge"));
        await AssertFieldsAsync(await _manager.GetAsync(Entries + "?sort=amount"), "sort: validation.invalid_format");

        var balance = await _manager.GetOkAsync<TrialBalanceResponse>($"{Root}/trial-balance?from={First1405:yyyy-MM-dd}&to={Last1405:yyyy-MM-dd}");
        Assert.Equal(
            [("1100", FundCode.ResidentOperating, 0L, 20L), ("1100", FundCode.Reserve, 30L, 0L), ("4600", FundCode.Reserve, 0L, 30L), ("5200", FundCode.ResidentOperating, 20L, 0L)],
            balance.Items.Select(i => (i.AccountCode, i.Fund, i.Debit, i.Credit)));
        await AssertFieldsAsync(await _manager.GetAsync(Root + "/trial-balance"), "from: validation.required", "to: validation.required");
        await AssertFieldsAsync(await _manager.GetAsync($"{Root}/trial-balance?from=2026-05-02&to=2026-05-01"), "to: validation.end_before_start");
    }

    [Fact]
    public async Task A_repeated_key_answers_the_same_and_posts_once()
    {
        var key = Guid.NewGuid();
        var body = Expense(Today, 100);

        await AssertRefusedAsync(await _manager.PostAsync(Entries, body), HttpStatusCode.BadRequest, "idempotency.key_required");
        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => _manager.PostOkAsync<JournalEntryDetails>(Entries, body, key)));
        Assert.Single(answers.Select(a => a.Id).Distinct());
        Assert.Equal(1, (await ListAsync("")).Total);
        Assert.Equivalent(answers[0], await _manager.PostOkAsync<JournalEntryDetails>(Entries, body, key));
        await AssertRefusedAsync(await _manager.PostAsync(Entries, Expense(Today, 101), idempotencyKey: key), HttpStatusCode.UnprocessableEntity, "idempotency.key_reused");

        // A refused request does not use up its key.
        var second = Guid.NewGuid();
        await AssertFieldsAsync(await _manager.PostAsync(Entries, Expense(Today, 5, "5999"), idempotencyKey: second), "lines[0].accountCode: validation.unknown_reference");
        await _manager.PostOkAsync<JournalEntryDetails>(Entries, Expense(Today, 5), second);

        // The clean-up forgets keys after a day.
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", Access.SetupData.AdminPassword);
        await admin.PostOkAsync<Contracts.System.JobRunItem>("system/jobs/IdempotencyCleanup/run", null);
        Assert.Equal(2, await _host.WithDbAsync(db => db.IdempotencyRecords.CountAsync()));
        _host.Clock.Advance(TimeSpan.FromHours(25));
        using var later = await StaffAccounts.SignInAsync(_host, "admin", Access.SetupData.AdminPassword);
        await later.PostOkAsync<Contracts.System.JobRunItem>("system/jobs/IdempotencyCleanup/run", null);
        Assert.Equal(0, await _host.WithDbAsync(db => db.IdempotencyRecords.CountAsync()));
    }

    private Task<HttpResponseMessage> PostRawAsync(PostAdjustingEntryRequest entry) => _manager.PostAsync(Entries, entry, idempotencyKey: Guid.NewGuid());

    private Task<HttpResponseMessage> ReverseRawAsync(long id, DateOnly date, string reason) =>
        _manager.PostAsync($"{Entries}/{id}/reverse", new ReverseEntryRequest(date, reason), idempotencyKey: Guid.NewGuid());

    private Task<PagedList<JournalEntryItem>> ListAsync(string query) => _manager.GetOkAsync<PagedList<JournalEntryItem>>($"{Entries}?{query}");

    private async Task<IEnumerable<long>> AmountsAsync(string query) => (await ListAsync(query)).Items.Select(e => e.Amount);
}
