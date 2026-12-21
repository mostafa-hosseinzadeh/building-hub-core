using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Ledger;

/// <summary>The group an account belongs to; reports and the accounts page group by it.</summary>
public enum AccountType
{
    Asset,
    Liability,
    FundBalance,
    Income,
    OperationalExpense,
    CapitalExpense,
    ExceptionalExpense,
}

/// <summary>An account of the building's chart (<c>Ledger.Account</c>, R-0007 FR-1). The fixed chart
/// (<see cref="ChartOfAccounts"/>) is seeded with the building. The code never changes, so entries name accounts by
/// it.</summary>
public sealed class Account : TrackedEntity, ITenantOwned
{
    public const int CodeMaxLength = 10;
    public const int NameMaxLength = 100;

    private Account()
    {
        Code = "";
        NameFa = "";
        NameEn = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public string Code { get; private set; }

    public string NameFa { get; private set; }

    public string NameEn { get; private set; }

    public AccountType Type { get; private set; }

    /// <summary>The system posts to this account itself: it may be renamed but not deactivated.</summary>
    public bool IsSystem { get; private set; }

    /// <summary>False when the account takes no new entries.</summary>
    public bool IsActive { get; private set; } = true;

    internal static Account Seed(string code, AccountType type, bool isSystem, string nameFa, string nameEn) =>
        new() { Code = code, Type = type, IsSystem = isSystem, NameFa = nameFa, NameEn = nameEn };
}
