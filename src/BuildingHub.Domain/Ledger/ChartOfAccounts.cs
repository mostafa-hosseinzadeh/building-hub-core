using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Ledger;

/// <summary>The fixed chart of accounts and the four funds every building starts with (R-0007 FR-1, FR-2), read from
/// the embedded <c>ChartOfAccounts.csv</c> and <c>Funds.csv</c>. They hold the names the owner accepted
/// (docs/domain/README.md); names never contain a comma.</summary>
public static class ChartOfAccounts
{
    /// <summary>The bank account.</summary>
    public const string Bank = "1100";

    /// <summary>The cash box.</summary>
    public const string CashBox = "1110";

    /// <summary>What residencies owe, by tenure.</summary>
    public const string ReceivableFromResidents = "1200";

    /// <summary>What ownerships owe, by tenure.</summary>
    public const string ReceivableFromOwners = "1210";

    /// <summary>What residencies paid in advance, by tenure.</summary>
    public const string AdvancesFromResidents = "2100";

    /// <summary>What ownerships paid in advance, by tenure.</summary>
    public const string AdvancesFromOwners = "2110";

    /// <summary>What the building owes its managers, by term.</summary>
    public const string PayableToManager = "2200";

    /// <summary>What a fund had when the books started (R-0032 FR-5).</summary>
    public const string OpeningBalances = "3900";

    /// <summary>The collection buffer of charges (R-0008 FR-7).</summary>
    public const string BufferContributions = "4500";

    /// <summary>What rounding shares up adds (R-0008 FR-6).</summary>
    public const string RoundingDifferences = "4900";

    /// <summary>Whether lines of the account name a money account (R-0029 FR-5).</summary>
    public static bool HoldsMoney(string accountCode) => accountCode is Bank or CashBox;

    /// <summary>New accounts for a new building.</summary>
    public static IReadOnlyList<Account> CreateAccounts() =>
        [.. SeedFile.Rows("Ledger.ChartOfAccounts.csv", "Code,Type,IsSystem,NameFa,NameEn")
            .Select(r => Account.Seed(r[0], Enum.Parse<AccountType>(r[1]), bool.Parse(r[2]), r[3], r[4]))];

    /// <summary>New funds for a new building.</summary>
    public static IReadOnlyList<Fund> CreateFunds() =>
        [.. SeedFile.Rows("Ledger.Funds.csv", "Code,NameFa,NameEn").Select(r => Fund.Seed(Enum.Parse<FundCode>(r[0]), r[1], r[2]))];

    /// <summary>The account that holds a fund's balance; closing a year moves its result there (R-0007 FR-7).</summary>
    public static string BalanceAccountOf(FundCode fund) => fund switch
    {
        FundCode.Owner => "3100",
        FundCode.ResidentOperating => "3200",
        FundCode.Reserve => "3300",
        FundCode.ShortfallCoverage => "3400",
        _ => throw new ArgumentOutOfRangeException(nameof(fund)),
    };

    /// <summary>Whether a manual adjusting entry may use the account (R-0007 FR-9): not the receivables, advances and
    /// payable to the manager, nor the fund balances, which their own forms keep equal to the records behind them.</summary>
    public static bool AllowsAdjusting(Account account)
    {
        ArgumentNullException.ThrowIfNull(account);
        return account.Type != AccountType.FundBalance && account.Code is not (ReceivableFromResidents or ReceivableFromOwners or AdvancesFromResidents or AdvancesFromOwners or PayableToManager);
    }
}
