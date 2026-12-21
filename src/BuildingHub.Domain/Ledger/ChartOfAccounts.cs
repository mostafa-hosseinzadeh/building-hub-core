namespace BuildingHub.Domain.Ledger;

/// <summary>The fixed chart of accounts and the four funds every building starts with (R-0007 FR-1, FR-2), read from
/// the embedded <c>ChartOfAccounts.csv</c> and <c>Funds.csv</c>. They hold the names the owner accepted
/// (docs/domain/README.md); names never contain a comma.</summary>
public static class ChartOfAccounts
{
    /// <summary>New accounts for a new building.</summary>
    public static IReadOnlyList<Account> CreateAccounts() =>
        [.. Rows("ChartOfAccounts.csv", "Code,Type,IsSystem,NameFa,NameEn")
            .Select(r => Account.Seed(r[0], Enum.Parse<AccountType>(r[1]), bool.Parse(r[2]), r[3], r[4]))];

    /// <summary>New funds for a new building.</summary>
    public static IReadOnlyList<Fund> CreateFunds() =>
        [.. Rows("Funds.csv", "Code,NameFa,NameEn").Select(r => Fund.Seed(Enum.Parse<FundCode>(r[0]), r[1], r[2]))];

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
        return account.Type != AccountType.FundBalance && account.Code is not ("1200" or "1210" or "2100" or "2110" or "2200");
    }

    private static List<string[]> Rows(string file, string header)
    {
        var resource = $"BuildingHub.Domain.Ledger.{file}";
        using var stream = typeof(ChartOfAccounts).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Embedded resource {resource} is missing.");
        using var reader = new StreamReader(stream);
        var lines = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var columns = header.Split(',').Length;
        var rows = lines.Skip(1).Select(l => l.Split(',')).ToList();
        return lines[0] == header && rows.TrueForAll(r => r.Length == columns)
            ? rows
            : throw new FormatException($"{file} is malformed.");
    }
}
