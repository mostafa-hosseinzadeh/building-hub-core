using BuildingHub.Domain.Calendar;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;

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

    /// <summary>Income and expense accounts count within a fiscal year and are emptied by its closing entries; the
    /// others carry their balance on.</summary>
    public bool CountsWithinYear => IsYearly(Type);

    public static bool IsYearly(AccountType type) =>
        type is AccountType.Income or AccountType.OperationalExpense or AccountType.CapitalExpense or AccountType.ExceptionalExpense;

    /// <summary>True when credits raise the account's balance: liabilities, fund balances and income.</summary>
    public static bool IsCreditNormal(AccountType type) => type is AccountType.Liability or AccountType.FundBalance or AccountType.Income;

    /// <summary>Adds an account of the manager's own (R-0007 FR-1): four digits that start with the group's digit.
    /// Fund balance accounts are fixed, because closing a year posts to one per fund.</summary>
    public static Result<Account> Add(AccountType type, string? code, string? nameFa, string? nameEn)
    {
        var errors = new List<DomainError>();
        var digit = type switch
        {
            AccountType.Asset => '1',
            AccountType.Liability => '2',
            AccountType.Income => '4',
            AccountType.OperationalExpense => '5',
            AccountType.CapitalExpense or AccountType.ExceptionalExpense => '6',
            _ => '\0',
        };
        var account = new Account { Type = type, Code = Digits.ToWestern(TextRules.RequiredText(code, CodeMaxLength, "code", errors)) };
        if (digit == '\0')
        {
            errors.Add(new DomainError(PeopleErrors.NotApplicable, "type"));
        }
        else if (errors.Count == 0 && (account.Code.Length != 4 || account.Code[0] != digit || !account.Code.All(char.IsAsciiDigit)))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "code"));
        }

        errors.AddRange(account.Rename(nameFa, nameEn));
        return errors.Count == 0 ? account : Result.Failure<Account>(errors);
    }

    /// <summary>Changes the names; code and type stay. Nothing changes when there are errors.</summary>
    public IReadOnlyList<DomainError> Rename(string? nameFa, string? nameEn)
    {
        var errors = new List<DomainError>();
        var fa = TextRules.RequiredText(nameFa, NameMaxLength, "nameFa", errors);
        var en = TextRules.RequiredText(nameEn, NameMaxLength, "nameEn", errors);
        if (errors.Count == 0)
        {
            (NameFa, NameEn) = (fa, en);
        }

        return errors;
    }

    public void Activate() => IsActive = true;

    /// <summary>Stops new entries. The caller checks that no open year has a balance here.</summary>
    public void Deactivate()
    {
        if (IsSystem)
        {
            throw new InvalidOperationException("The system posts to this account itself.");
        }

        IsActive = false;
    }

    internal static Account Seed(string code, AccountType type, bool isSystem, string nameFa, string nameEn) =>
        new() { Code = code, Type = type, IsSystem = isSystem, NameFa = nameFa, NameEn = nameEn };
}
