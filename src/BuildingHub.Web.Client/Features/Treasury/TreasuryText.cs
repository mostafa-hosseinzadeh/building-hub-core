using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Web.Client.Formatting;
using BuildingHub.Web.Client.Resources;
using Microsoft.Extensions.Localization;

namespace BuildingHub.Web.Client.Features.Treasury;

/// <summary>How the pages of money, expenses and payees name things, and who opens them.</summary>
public static class TreasuryText
{
    /// <summary>The most files an expense or other income takes.</summary>
    public const int MaxFiles = 10;

    /// <summary>The longest name of a payee, as the server takes it.</summary>
    public const int PayeeNameMaxLength = 100;

    /// <summary>Who reads what the building spends and whom it pays.</summary>
    public static Role[] Readers { get; } = [Role.Manager, Role.Auditor, Role.Administrator];

    /// <summary>The funds that records of spending and income name. The shortfall reserve is not among them: it is filled by
    /// charges and used by moving money to the fund that is short (prototypes/m3/expenses.html).</summary>
    public static IReadOnlyList<FundCode> SpendingFunds { get; } = [FundCode.Owner, FundCode.ResidentOperating, FundCode.Reserve];

    /// <summary>A bank number in groups of four, or its last four characters when the user may not see all of it.</summary>
    public static string Number(string? number, string last4)
    {
        if (number is null)
        {
            return "•••• " + last4;
        }

        return string.Join(' ', number.Chunk(4).Select(c => new string(c)));
    }

    public static string Bank(BankItem bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return LocalText.Of(bank.NameFa, bank.NameEn);
    }

    public static string Category(CostCategoryItem category)
    {
        ArgumentNullException.ThrowIfNull(category);
        return LocalText.Of(category.NameFa, category.NameEn);
    }

    /// <summary>Whether an expense is operational, capital or exceptional: the type of its category's account.</summary>
    public static string ExpenseKind(AccountType type, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text["ExpenseKind." + type].Value;
    }

    /// <summary>A number in a drop-down: its kind, then the number.</summary>
    public static string Option(PaymentDetailItem detail, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(detail);
        ArgumentNullException.ThrowIfNull(text);
        // The isolate keeps the groups of the number in order inside a Persian line; an option takes no markup.
        return text["BankNumberKind." + detail.Kind].Value + " \u2066" + Number(detail.Number, detail.Last4) + "\u2069";
    }

    /// <summary>The page of the record behind a journal entry, or null when it has none or the user may not open it.</summary>
    public static (string Path, string TextKey)? RecordOf(string? sourceType, long? sourceId, IReadOnlyCollection<Role> roles)
    {
        ArgumentNullException.ThrowIfNull(roles);
        var reads = Readers.Any(roles.Contains);
        return (sourceType, sourceId) switch
        {
            ("ChargeBatch", { } id) when reads => ($"charges/{id}", "OpenCharge"),
            ("Expense", { } id) when reads => ($"expenses/{id}", "OpenExpense"),
            ("OtherIncome", { } id) when reads => ($"income/{id}", "OpenIncome"),
            ("Transfer", not null) when reads => ("money", "OpenMoney"),
            ("ManagerReimbursement", not null) when reads || roles.Contains(Role.PastManager) => ("manager-account", "OpenManagerAccount"),
            ("OpeningBalances", not null) when reads => ("opening-balances", "OpenStartOfBooks"),
            _ => null,
        };
    }
}
