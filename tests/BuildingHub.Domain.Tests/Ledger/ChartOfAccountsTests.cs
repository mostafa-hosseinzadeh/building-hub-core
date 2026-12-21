using BuildingHub.Domain.Ledger;

namespace BuildingHub.Domain.Tests.Ledger;

/// <summary>The fixed chart and funds of docs/domain/README.md (R-0007 FR-1, FR-2).</summary>
public sealed class ChartOfAccountsTests
{
    [Fact]
    public void The_chart_has_the_36_accounts_with_unique_codes_and_both_names()
    {
        var accounts = ChartOfAccounts.CreateAccounts();

        Assert.Equal(36, accounts.Count);
        Assert.Equal(36, accounts.Select(a => a.Code).Distinct().Count());
        Assert.All(accounts, a =>
        {
            Assert.NotEmpty(a.NameFa);
            Assert.NotEmpty(a.NameEn);
            Assert.True(a.IsActive);
        });
    }

    [Theory]
    [InlineData("1100", AccountType.Asset, true, "حساب بانکی", "Bank account")]
    [InlineData("2900", AccountType.Liability, false, "پرداختنی‌های دیگر", "Other payables")]
    [InlineData("3400", AccountType.FundBalance, true, "ماندهٔ ذخیرهٔ پوشش کسری", "Shortfall coverage reserve balance")]
    [InlineData("5400", AccountType.OperationalExpense, false, "تعمیرهای جزئی", "Minor repairs")]
    [InlineData("6900", AccountType.ExceptionalExpense, true, "بدهی‌های بخشیده", "Write-offs of uncollectable debts")]
    public void An_account_has_its_type_names_and_whether_the_system_posts_to_it(string code, AccountType type, bool isSystem, string nameFa, string nameEn)
    {
        var account = Assert.Single(ChartOfAccounts.CreateAccounts(), a => a.Code == code);

        Assert.Equal((type, isSystem, nameFa, nameEn), (account.Type, account.IsSystem, account.NameFa, account.NameEn));
    }

    [Fact]
    public void There_is_one_fund_of_each_kind() =>
        Assert.Equal(Enum.GetValues<FundCode>(), ChartOfAccounts.CreateFunds().Select(f => f.Code));
}
