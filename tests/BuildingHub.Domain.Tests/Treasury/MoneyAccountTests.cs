using BuildingHub.Domain.Charges;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.Rules;
using BuildingHub.Domain.Treasury;

namespace BuildingHub.Domain.Tests.Treasury;

/// <summary>The bank account's details (R-0029 FR-1 to FR-3, FR-6), the entries of expenses and the first cost categories.
/// Synthetic numbers.</summary>
public sealed class MoneyAccountTests
{
    private static readonly Money MaxReserve = Money.FromRials(1_000_000);
    private static readonly DateOnly Day = new(2026, 12, 21);

    private static BankAccountInput Input => new(
        7, "100-200-3001", " Sample Branch ", "0101", ["Sample Holder", " ", "Second Holder"], "IR59 0990 0000 0000 0100 2003 01", null, 1_000_000, 101_000_000, 80_000_000);

    [Fact]
    public void The_rest_of_the_opening_balance_is_the_holders_own()
    {
        var account = MoneyAccount.OpenBank(MoneyAccount.Check(Input, MaxReserve).Value, Day);

        Assert.Equal(20_000_000, account.OpeningPersonalBalance.Rials);
        Assert.Equal(80_000_000, account.OpeningBuildingBalance.Rials);
        Assert.Equal(["Sample Holder", "Second Holder"], account.Holders);
        Assert.Equal(("Sample Branch", "0101", Day), (account.BranchName, account.BranchCode, account.ActiveFrom));
    }

    [Fact]
    public void Building_money_missing_on_the_first_day_makes_the_personal_balance_negative()
    {
        var account = MoneyAccount.OpenBank(MoneyAccount.Check(Input with { BuildingBalance = 100_500_000 }, MaxReserve).Value, Day);

        Assert.Equal(-500_000, account.OpeningPersonalBalance.Rials);
    }

    [Theory]
    [InlineData(1_000_000, null)]
    [InlineData(1_000_001, "treasury.reserve_too_large")]
    [InlineData(-1, "validation.out_of_range")]
    public void The_reserve_is_between_zero_and_the_banks_largest(long reserve, string? code) =>
        Assert.Equal(code, MoneyAccount.Check(Input with { Reserve = reserve }, MaxReserve).Errors.SingleOrDefault()?.Code);

    [Fact]
    public void Wrong_check_digits_and_missing_details_are_told_by_field()
    {
        var wrong = MoneyAccount.Check(Input with { Iban = "IR580990000000000100200301", CardNumber = "6099990000000011" }, MaxReserve);
        Assert.Equal([("iban", "treasury.iban_invalid"), ("cardNumber", "treasury.card_invalid")], wrong.Errors.Select(e => (e.Field!, e.Code)));

        var missing = MoneyAccount.Check(Input with { AccountNumber = " ", HolderNames = [""], BranchCode = "A1" }, MaxReserve);
        Assert.Equal(["accountNumber", "branchCode", "holderNames"], missing.Errors.Select(e => e.Field!).Order());
    }

    [Theory]
    [InlineData(PaidFrom.Bank, "1100")]
    [InlineData(PaidFrom.CashBox, "1110")]
    [InlineData(PaidFrom.Manager, "2200")]
    public void An_expense_is_posted_by_the_standard_table(PaidFrom paidFrom, string credited)
    {
        var expense = Expense.Create(Day, Day, 1, FundCode.Owner, 4, 2_000_000, "Pipe", paidFrom, null, "Plumber").Value;

        var draft = expense.Draft("6200", 9);

        Assert.Empty(draft.Validate());
        Assert.Equal([("6200", true), (credited, false)], draft.Lines.Select(l => (l.AccountCode, l.IsDebit)));
        Assert.All(draft.Lines, l => Assert.Equal((FundCode.Owner, 2_000_000L, 4L), (l.Fund, l.Amount.Rials, l.BlockId!.Value)));
        Assert.Equal(paidFrom == PaidFrom.Manager ? 9L : null, draft.Lines[1].ManagementTermId);
    }

    [Fact]
    public void An_expense_names_one_payee_and_a_day_that_has_come()
    {
        var both = Expense.Create(Day.AddDays(1), Day, 1, FundCode.Owner, null, 0, "Pipe", PaidFrom.Bank, 5, "Plumber");
        Assert.Equal(["amount", "date", "payeeName"], both.Errors.Select(e => e.Field!).Order());

        var none = Expense.Create(Day, Day, 1, FundCode.Owner, null, 100, " ", PaidFrom.Bank, null, null);
        Assert.Equal(["description", "payeeName"], none.Errors.Select(e => e.Field!).Order());
    }

    [Fact]
    [Trait("AC", "R-0008.FR-4")]
    public void The_first_categories_use_accounts_of_the_chart_and_free_vacant_homes_of_utilities()
    {
        var accounts = ChartOfAccounts.CreateAccounts();
        var categories = StartingCategories.Create(accounts.Select((a, i) => (a.Code, Id: i + 1L)).ToDictionary(a => a.Code, a => a.Id));

        Assert.Equal(14, categories.Count);
        Assert.Equal(["Water", "Gas", "Electricity"], categories.Where(c => c.Vacancy == VacancyTreatment.None).Select(c => c.NameEn));
        Assert.Equal(["Monthly charge", "Reserve contribution"], categories.Where(c => c.ExpenseAccountId is null).Select(c => c.NameEn));
        Assert.Equal(["Building improvements", "Major repairs", "Equipment"], categories.Where(c => c.Payer == PayerRole.Owner).Select(c => c.NameEn));
        Assert.All(categories.Where(c => c.ExpenseAccountId is not null), c => Assert.True(
            accounts[(int)c.ExpenseAccountId!.Value - 1].Type is AccountType.OperationalExpense or AccountType.CapitalExpense));
        Assert.All(categories.Where(c => c.IncomeAccountId is not null), c => Assert.Equal(AccountType.Income, accounts[(int)c.IncomeAccountId!.Value - 1].Type));
    }

    [Fact]
    public void A_category_needs_an_account_and_a_percentage_only_for_that_treatment()
    {
        var input = new CostCategoryInput("آب", "Water", PayerRole.Resident, FundCode.ResidentOperating, null, null, VacancyTreatment.Percentage, 100);
        Assert.Equal([("expenseAccountId", "validation.required"), ("vacancyPercent", "validation.out_of_range")], CostCategory.Create(input).Errors.Select(e => (e.Field!, e.Code)));

        var category = CostCategory.Create(input with { ExpenseAccountId = 5, VacancyPercent = 50 }).Value;
        Assert.False(category.ChangesPosting(input with { ExpenseAccountId = 5, NameEn = "Drinking water", Vacancy = VacancyTreatment.None }));
        Assert.True(category.ChangesPosting(input with { ExpenseAccountId = 5, Fund = FundCode.Reserve }));
    }

    [Theory]
    [InlineData(JournalEntryKind.CashDeposit, true)]
    [InlineData(JournalEntryKind.Reimbursement, true)]
    [InlineData(JournalEntryKind.FundTransfer, false)]
    [InlineData(JournalEntryKind.Expense, false)]
    public void Only_moves_that_their_kind_explains_go_without_a_description(JournalEntryKind kind, bool allowed)
    {
        var draft = new JournalEntryDraft(Day, kind, "", [
            JournalLineDraft.Debit("1100", FundCode.Owner, Money.FromRials(5)), JournalLineDraft.Credit("1110", FundCode.Owner, Money.FromRials(5))]);

        Assert.Equal(allowed, draft.Validate().Count == 0);
    }
}
