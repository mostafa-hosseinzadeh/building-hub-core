using System.Net;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Domain.Access;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static BuildingHub.Integration.Tests.Ledger.LedgerData;
using static BuildingHub.Integration.Tests.Treasury.TreasuryData;

namespace BuildingHub.Integration.Tests.Treasury;

/// <summary>The building's one bank account: its details, its replacement, and the money account on every line of the bank and
/// the cash box (R-0012 FR-4, R-0029 FR-1 to FR-6).</summary>
public sealed class BankAccountTests(DatabaseFixture database) : IAsyncLifetime
{
    private AppHost _host = null!;
    private ApiClient _manager = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await StartAsync(database, bankAccount: false);
        _manager = await ManagerAsync(_host);
    }

    public async ValueTask DisposeAsync()
    {
        _manager.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    [Trait("AC", "R-0029.AC-3")]
    [Trait("AC", "R-0029.AC-4")]
    public async Task The_details_are_checked_before_the_account_is_added()
    {
        var banks = await _manager.GetOkAsync<IReadOnlyList<BankItem>>("banks");
        Assert.Equal(29, banks.Count);
        Assert.All(banks, b => Assert.Equal(1_000_000, b.MaxReserve));

        var account = await AccountAsync(_host, _manager);
        await AssertFieldsAsync(await _manager.PostAsync(Accounts, account with { Iban = "IR580990000000000100200301" }), "iban: treasury.iban_invalid");
        await AssertFieldsAsync(await _manager.PostAsync(Accounts, account with { CardNumber = "6099990000000011" }), "cardNumber: treasury.card_invalid");
        await AssertFieldsAsync(await _manager.PostAsync(Accounts, account with { Reserve = 1_000_001 }), "reserve: treasury.reserve_too_large");
        await AssertFieldsAsync(await _manager.PostAsync(Accounts, account with { BankId = 0 }), "bankId: validation.unknown_reference");
        await AssertFieldsAsync(await _manager.PostAsync(Accounts, account with { TotpCode = "000000" }), "totpCode: access.totp_invalid");
        Assert.Empty(await _manager.GetOkAsync<IReadOnlyList<BankAccountItem>>(Accounts));

        // Cash can be recorded before there is an account; the bank cannot, by an adjusting entry either.
        await ReceiveAsync(_manager, 500, MoneyAccountKind.CashBox);
        await AssertFieldsAsync(
            await _manager.PostAsync(ExpensesPath, await NewExpenseAsync(_manager, 100), idempotencyKey: Guid.NewGuid()), "paidFrom: treasury.bank_account_required");
        await AssertFieldsAsync(
            await _manager.PostAsync(Root + "/entries", Expense(Today, 100), idempotencyKey: Guid.NewGuid()), "lines[1].accountCode: treasury.bank_account_required");

        var added = Assert.Single(await _manager.PostOkAsync<IReadOnlyList<BankAccountItem>>(Accounts, account with { CardNumber = Card }));
        Assert.Equal(("1002003001", IbanA, Card), (added.AccountNumber.Number, added.Iban!.Number, added.CardNumber!.Number));
        Assert.Equal((101_000_000, 80_000_000, 20_000_000, 1_000_000), (added.OpeningBankBalance, added.OpeningBuildingBalance, added.OpeningPersonalBalance, added.Reserve));
        Assert.Equal((Today, null, 0L), (added.ActiveFrom, added.ActiveTo, added.Balance));

        // The personal balance is not in the ledger (ADR 0024).
        Assert.Equal((0L, 500L), await BalancesAsync());
    }

    [Fact]
    [Trait("AC", "R-0012.AC-2")]
    public async Task A_second_active_account_is_refused_also_at_the_same_moment()
    {
        var (a, b) = (await AccountAsync(_host, _manager), await AccountAsync(_host, _manager, "1002004002", IbanB));
        var answers = await Task.WhenAll(_manager.PostAsync(Accounts, a), _manager.PostAsync(Accounts, b));

        Assert.Single(answers, r => r.StatusCode == HttpStatusCode.OK);
        await ApiClient.AssertProblemAsync(answers.Single(r => r.StatusCode != HttpStatusCode.OK), HttpStatusCode.Conflict, "treasury.one_active_bank_account");
        Array.ForEach(answers, r => r.Dispose());
        await AssertRefusedAsync(await _manager.PostAsync(Accounts, b), HttpStatusCode.Conflict, "treasury.one_active_bank_account");
        Assert.Single(await _manager.GetOkAsync<IReadOnlyList<BankAccountItem>>(Accounts));
    }

    [Fact]
    [Trait("AC", "R-0029.AC-8")]
    public async Task A_replaced_account_is_left_empty_and_known_by_itself()
    {
        var old = await AddAccountAsync(_host, _manager);
        await ReceiveAsync(_manager, 900, MoneyAccountKind.Bank, FundCode.Reserve);
        await ReceiveAsync(_manager, 300, MoneyAccountKind.Bank);
        var expense = await RecordAsync(_manager, await NewExpenseAsync(_manager, 400));

        var wanted = new ReplaceBankAccountRequest(Today, await AccountAsync(_host, _manager, "1002004002", IbanB));
        await AssertFieldsAsync(await ReplaceAsync(wanted with { Date = Today.AddDays(1) }), "date: validation.out_of_range");
        await AssertFieldsAsync(await ReplaceAsync(wanted with { Date = Today.AddDays(-1) }), "date: validation.out_of_range");
        await AssertFieldsAsync(await ReplaceAsync(wanted with { Account = wanted.Account with { Iban = "IR1" } }), "account.iban: validation.invalid_format");
        var key = Guid.NewGuid();
        var accounts = await _manager.PostOkAsync<IReadOnlyList<BankAccountItem>>($"{Accounts}/{old.Id}/replace", wanted, key);

        // A repeat with the same key needs no other code and changes nothing.
        var again = await _manager.PostOkAsync<IReadOnlyList<BankAccountItem>>($"{Accounts}/{old.Id}/replace", wanted with { Account = wanted.Account with { TotpCode = null } }, key);
        Assert.Equal(accounts.Select(a => a.Id), again.Select(a => a.Id));

        Assert.Equal([800L, 0L], accounts.Select(a => a.Balance));
        Assert.Equal([null, Today], accounts.Select(a => a.ActiveTo));
        var transfer = Assert.Single(await TransfersAsync());
        Assert.Equal((TransferKind.AccountReplacement, 800L, ""), (transfer.Kind, transfer.Amount, transfer.Description));

        // The resident fund was 100 short, and stays so in the new account.
        Assert.Equal([new FundAmount(FundCode.ResidentOperating, -100), new FundAmount(FundCode.Reserve, 900)], transfer.Amounts);
        var lines = (await _manager.GetOkAsync<JournalEntryDetails>($"{Root}/entries/{transfer.JournalEntryId}")).Lines;
        Assert.Equal(["3001", "4002"], lines.Select(l => l.MoneyAccount!.Last4!).Distinct().Order());

        await AssertRefusedAsync(
            await _manager.PostAsync($"{Transfers}/{transfer.Id}/reverse", new ReverseRecordRequest(Today, "Wrong"), idempotencyKey: Guid.NewGuid()),
            HttpStatusCode.Conflict,
            "treasury.transfer_not_reversible");
        await AssertRefusedAsync(await ReplaceAsync(wanted), HttpStatusCode.Conflict, "treasury.bank_account_closed");
        await AssertRefusedAsync(await _manager.PostAsync($"{Accounts}/{old.Id}/update", wanted.Account), HttpStatusCode.Conflict, "treasury.bank_account_closed");

        // What was paid from the old account comes back to the new one, so the old one stays empty.
        await _manager.PostOkAsync<ExpenseDetails>($"{ExpensesPath}/{expense.Expense.Id}/reverse", new ReverseRecordRequest(Today, "Wrong"), Guid.NewGuid());
        Assert.Equal([1200L, 0L], (await _manager.GetOkAsync<IReadOnlyList<BankAccountItem>>(Accounts)).Select(a => a.Balance));

        Task<HttpResponseMessage> ReplaceAsync(ReplaceBankAccountRequest input) => _manager.PostAsync($"{Accounts}/{old.Id}/replace", input, idempotencyKey: Guid.NewGuid());
    }

    [Fact]
    public async Task Expenses_recorded_while_the_account_is_replaced_never_stay_on_the_old_one()
    {
        var old = await AddAccountAsync(_host, _manager);
        await ReceiveAsync(_manager, 1_000, MoneyAccountKind.Bank);
        var expense = await NewExpenseAsync(_manager, 10);
        var wanted = new ReplaceBankAccountRequest(Today, await AccountAsync(_host, _manager, "1002004002", IbanB));

        var answers = await Task.WhenAll(
            Enumerable.Range(0, 6).Select(_ => _manager.PostAsync(ExpensesPath, expense, idempotencyKey: Guid.NewGuid()))
                .Append(_manager.PostAsync($"{Accounts}/{old.Id}/replace", wanted, idempotencyKey: Guid.NewGuid())));

        Assert.All(answers, a => Assert.Equal(HttpStatusCode.OK, a.StatusCode));
        Array.ForEach(answers, a => a.Dispose());
        Assert.Equal([940L, 0L], (await _manager.GetOkAsync<IReadOnlyList<BankAccountItem>>(Accounts)).Select(a => a.Balance));
    }

    [Fact]
    public async Task Changes_are_shown_masked_for_thirty_days_and_the_numbers_to_two_roles_only()
    {
        var account = await AddAccountAsync(_host, _manager);
        var same = await AccountAsync(_host, _manager);
        await _manager.PostOkAsync<IReadOnlyList<BankAccountItem>>($"{Accounts}/{account.Id}/update", same);
        var changed = Assert.Single(await _manager.PostOkAsync<IReadOnlyList<BankAccountItem>>(
            $"{Accounts}/{account.Id}/update", same with { AccountNumber = "1002004002", Iban = null, CardNumber = Card, Reserve = 0, TotpCode = StaffAccounts.TotpCode(_host, "manager") }));
        Assert.Equal(("1002004002", null, Card, 21_000_000L), (changed.AccountNumber.Number, changed.Iban, changed.CardNumber!.Number, changed.OpeningPersonalBalance));

        await StaffAccounts.CreateAsync(_host, "auditor", Role.Auditor);
        using var auditor = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        Assert.Equal("1002004002", Assert.Single(await auditor.GetOkAsync<IReadOnlyList<BankAccountItem>>(Accounts)).AccountNumber.Number);
        Assert.Equal(new BankAccountNumber(null, "4002"), Assert.Single(await admin.GetOkAsync<IReadOnlyList<BankAccountItem>>(Accounts)).AccountNumber);

        var changes = await auditor.GetOkAsync<IReadOnlyList<BankAccountChange>>(TreasuryRoot + "/bank-account-changes");
        Assert.Equal([BankAccountAction.Changed, BankAccountAction.Added], changes.Select(c => c.Action));
        Assert.Equal(["reserve", "iban", "cardNumber", "accountNumber"], changes[0].Fields);
        Assert.Equal(["0301", "3001"], changes[0].From.Select(n => n.Last4));
        Assert.Equal(["0019", "4002"], changes[0].To.Select(n => n.Last4));
        Assert.Equal(TimeSpan.FromDays(30), changes[0].ShownUntil - changes[0].ChangedAt);

        var audited = await _host.WithDbAsync(db => db.AuditEvents.AsNoTracking().Select(e => e.Changes).ToListAsync());
        Assert.DoesNotContain(audited, c => c is not null
            && (c.Contains("1002003001", StringComparison.Ordinal) || c.Contains("1002004002", StringComparison.Ordinal)
                || c.Contains(IbanA, StringComparison.Ordinal) || c.Contains(Card, StringComparison.Ordinal) || c.Contains("Sample Holder", StringComparison.Ordinal)));

        _host.Clock.Advance(TimeSpan.FromDays(31));
        using var later = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);
        Assert.Empty(await later.GetOkAsync<IReadOnlyList<BankAccountChange>>(TreasuryRoot + "/bank-account-changes"));
    }

    private async Task<(long Bank, long Cash)> BalancesAsync()
    {
        var money = await MoneyAsync(_manager);
        return (money.BankBalance, money.CashBalance);
    }

    private async Task<IReadOnlyList<TransferItem>> TransfersAsync() => (await _manager.GetOkAsync<Contracts.Common.PagedList<TransferItem>>(Transfers)).Items;
}
