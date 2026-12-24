using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Integration.Tests.Infrastructure;
using static BuildingHub.Integration.Tests.Ledger.LedgerData;

namespace BuildingHub.Integration.Tests.Treasury;

/// <summary>Short forms the treasury tests share. Synthetic numbers of a bank code no bank has.</summary>
internal static class TreasuryData
{
    public const string TreasuryRoot = "buildings/sample-tower/treasury";
    public const string Accounts = TreasuryRoot + "/bank-accounts";
    public const string ExpensesPath = TreasuryRoot + "/expenses";
    public const string Transfers = TreasuryRoot + "/transfers";
    public const string IncomePath = TreasuryRoot + "/other-income";
    public const string Reimbursements = TreasuryRoot + "/reimbursements";
    public const string Categories = "buildings/sample-tower/charges/cost-categories";
    public const string PeopleRoot = "buildings/sample-tower/people";
    public const string IbanA = "IR590990000000000100200301";
    public const string IbanB = "IR480990000000000100200402";
    public const string Card = "6099990000000019";

    public static async Task<SaveBankAccountRequest> AccountAsync(AppHost host, ApiClient manager, string number = "1002003001", string? iban = IbanA)
    {
        var bank = (await manager.GetOkAsync<IReadOnlyList<BankItem>>("banks"))[0];
        return new SaveBankAccountRequest(
            bank.Id, number, "Sample Branch", "0101", ["Sample Holder"], iban, null, 1_000_000, 101_000_000, 80_000_000, StaffAccounts.TotpCode(host, "manager"));
    }

    public static async Task<BankAccountItem> AddAccountAsync(AppHost host, ApiClient manager) =>
        (await manager.PostOkAsync<IReadOnlyList<BankAccountItem>>(Accounts, await AccountAsync(host, manager)))[0];

    public static async Task<long> CategoryAsync(ApiClient manager, string nameEn = "Minor repairs") =>
        (await manager.GetOkAsync<IReadOnlyList<CostCategoryItem>>(Categories)).Single(c => c.NameEn == nameEn).Id;

    public static async Task<RecordExpenseRequest> NewExpenseAsync(ApiClient manager, long amount, PaidFrom paidFrom = PaidFrom.Bank, FundCode fund = FundCode.ResidentOperating) =>
        new(Today, await CategoryAsync(manager), fund, amount, "Garage pipe", paidFrom, PayeeName: "Plumber");

    public static async Task<ExpenseDetails> RecordAsync(ApiClient manager, RecordExpenseRequest expense) =>
        (await manager.PostOkAsync<RecordExpenseResponse>(ExpensesPath, expense, Guid.NewGuid())).Expense;

    /// <summary>Other income of a fund, which is how the tests give it money.</summary>
    public static async Task<OtherIncomeItem> ReceiveAsync(
        ApiClient manager, long amount, MoneyAccountKind into, FundCode fund = FundCode.ResidentOperating, long? block = null)
    {
        var account = (await manager.GetOkAsync<AccountsResponse>(Root + "/accounts")).Items.Single(a => a.Code == "4600").Id;
        return await manager.PostOkAsync<OtherIncomeItem>(IncomePath, new RecordOtherIncomeRequest(Today, account, fund, amount, "Antenna rent", into, block), Guid.NewGuid());
    }

    public static Task<MoneyOverview> MoneyAsync(ApiClient client) => client.GetOkAsync<MoneyOverview>(TreasuryRoot + "/money");

    public static Task OwnDetailsAsync(AppHost host, ApiClient manager, string number = IbanB) => manager.PostOkAsync<IReadOnlyList<PaymentDetailItem>>(
        PeopleRoot + "/manager-payment-details", new SavePaymentDetailRequest(BankNumberKind.Iban, number, null, "Sample Manager", true, StaffAccounts.TotpCode(host, "manager")));

    /// <summary>The lines of an entry as <c>code fund debit credit</c>.</summary>
    public static async Task<IReadOnlyList<(string Code, FundCode Fund, long Debit, long Credit)>> LinesAsync(ApiClient client, long entry) =>
        [.. (await client.GetOkAsync<JournalEntryDetails>($"{Root}/entries/{entry}")).Lines.Select(l => (l.AccountCode, l.Fund, l.Debit, l.Credit))];
}
