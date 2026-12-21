using BuildingHub.Contracts.Ledger;

namespace BuildingHub.Web.Client.Features.Ledger;

/// <summary>The groups of the accounts page. Capital and exceptional expenses share one, as their codes do.</summary>
public static class AccountGroups
{
    /// <summary>The groups a manager may add to: fund balances are fixed (R-0007 FR-1).</summary>
    public static IReadOnlyList<AccountType> Addable { get; } =
        [AccountType.Asset, AccountType.Liability, AccountType.Income, AccountType.OperationalExpense, AccountType.CapitalExpense];

    public static AccountType Of(AccountType type) => type == AccountType.ExceptionalExpense ? AccountType.CapitalExpense : type;

    /// <summary>The first free code of the group in steps of ten, or null when all are taken.</summary>
    public static string? NextCode(AccountType group, IEnumerable<AccountItem> accounts)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        var first = group switch
        {
            AccountType.Asset => 1100,
            AccountType.Liability => 2100,
            AccountType.Income => 4100,
            AccountType.OperationalExpense => 5100,
            _ => 6100,
        };
        var taken = accounts.Select(a => a.Code).ToHashSet(StringComparer.Ordinal);
        return Enumerable.Range(0, 90).Select(i => $"{first + (i * 10)}").FirstOrDefault(c => !taken.Contains(c));
    }
}
