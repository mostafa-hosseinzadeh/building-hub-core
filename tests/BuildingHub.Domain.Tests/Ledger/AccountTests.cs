using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;

namespace BuildingHub.Domain.Tests.Ledger;

/// <summary>The manager's own accounts and the accounts an adjusting entry may use (R-0007 FR-1, FR-9).</summary>
public sealed class AccountTests
{
    [Theory]
    [InlineData(AccountType.Asset, "1300")]
    [InlineData(AccountType.Liability, "2300")]
    [InlineData(AccountType.Income, "4700")]
    [InlineData(AccountType.OperationalExpense, "۵۴۱۰")]
    [InlineData(AccountType.CapitalExpense, "6400")]
    [InlineData(AccountType.ExceptionalExpense, "6950")]
    public void An_account_is_added_under_its_groups_digit(AccountType type, string code)
    {
        var account = Account.Add(type, code, " باغبانی ", "Gardening").Value;

        Assert.Equal((type, "باغبانی", "Gardening", false, true), (account.Type, account.NameFa, account.NameEn, account.IsSystem, account.IsActive));
        Assert.All(account.Code, c => Assert.True(char.IsAsciiDigit(c)));
    }

    [Theory]
    [InlineData(AccountType.Asset, "5410", "code", "validation.invalid_format")]
    [InlineData(AccountType.OperationalExpense, "541", "code", "validation.invalid_format")]
    [InlineData(AccountType.OperationalExpense, "54a0", "code", "validation.invalid_format")]
    [InlineData(AccountType.OperationalExpense, "", "code", "validation.required")]
    [InlineData(AccountType.FundBalance, "3500", "type", "validation.not_applicable")]
    public void Other_codes_and_fund_balance_accounts_are_refused(AccountType type, string code, string field, string error) =>
        Assert.Equal(new DomainError(error, field), Assert.Single(Account.Add(type, code, "باغبانی", "Gardening").Errors));

    [Fact]
    public void A_refused_name_changes_nothing()
    {
        var account = Account.Add(AccountType.OperationalExpense, "5410", "باغبانی", "Gardening").Value;

        Assert.Equal(new DomainError("validation.required", "nameEn"), Assert.Single(account.Rename("گل‌کاری", " ")));
        Assert.Equal("باغبانی", account.NameFa);
    }

    [Fact]
    public void Adjusting_entries_do_not_use_accounts_kept_by_their_own_forms() =>
        Assert.Equal(
            ["1200", "1210", "2100", "2110", "2200", "3100", "3200", "3300", "3400", "3900"],
            ChartOfAccounts.CreateAccounts().Where(a => !ChartOfAccounts.AllowsAdjusting(a)).Select(a => a.Code));

    [Fact]
    public void Every_fund_has_a_balance_account_of_its_own()
    {
        var balances = ChartOfAccounts.CreateAccounts().Where(a => a.Type == AccountType.FundBalance).Select(a => a.Code).ToList();
        var used = Enum.GetValues<FundCode>().Select(ChartOfAccounts.BalanceAccountOf).ToList();

        Assert.Equal(4, used.Distinct().Count());
        Assert.All(used, code => Assert.Contains(code, balances));
    }
}
