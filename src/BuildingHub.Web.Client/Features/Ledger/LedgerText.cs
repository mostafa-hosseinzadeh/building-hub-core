using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Web.Client.Formatting;
using BuildingHub.Web.Client.Resources;
using Microsoft.Extensions.Localization;

namespace BuildingHub.Web.Client.Features.Ledger;

/// <summary>How the ledger's pages name accounts, years and entries.</summary>
public static class LedgerText
{
    /// <summary>Who reads the ledger (R-0007 FR-9): past managers see the entries of their terms.</summary>
    public static Role[] Readers { get; } = [Role.Manager, Role.Auditor, Role.PastManager, Role.Administrator];

    public static string Account(string code, string nameFa, string nameEn) => code + " " + LocalText.Of(nameFa, nameEn);

    public static string Year(FiscalYearItem year, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(year);
        ArgumentNullException.ThrowIfNull(text);
        return year.IsInitial ? text["InitialPeriodOf", year.Label].Value : year.IsGap ? text["GapPeriod", year.Label].Value : year.Label;
    }

    /// <summary>The description of an entry. Moves of money and reimbursements may have none: their kind says it.</summary>
    public static string Description(JournalEntryKind kind, string description, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(description);
        ArgumentNullException.ThrowIfNull(text);
        return description.Length > 0 ? description : text["EntryKind." + kind].Value;
    }

    /// <summary>An entry in the list: a reversal is named by the entry it reverses and a year close by its year,
    /// because the server keeps only the reason and the year for them. The entry a reversal belongs to is unknown to a
    /// past manager when it is outside their terms.</summary>
    public static string Title(JournalEntryItem entry, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(text);
        return entry switch
        {
            { Kind: JournalEntryKind.Reversal, Reverses: { } reversed } => text["ReversalOfEntry", reversed.Number].Value,
            { Kind: JournalEntryKind.YearClose } => text["CloseOfYear", entry.Description].Value,
            _ => Description(entry.Kind, entry.Description, text),
        };
    }
}
