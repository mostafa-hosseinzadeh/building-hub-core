using BuildingHub.Contracts.Ledger;
using BuildingHub.Web.Client.Formatting;
using BuildingHub.Web.Client.Resources;
using Microsoft.Extensions.Localization;

namespace BuildingHub.Web.Client.Features.Ledger;

/// <summary>One figure a correction changes, as the dialog shows it before posting (R-0032 FR-9).</summary>
public sealed record OpeningChange(string What, string Before, string After)
{
    /// <summary>What differs between two drafts of the same opening balances: the figures, then the balances of the funds.</summary>
    public static IReadOnlyList<OpeningChange> Between(OpeningDraft before, OpeningDraft after, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(text);
        var changes = new List<OpeningChange>();
        foreach (var (old, now) in before.Money.Zip(after.Money))
        {
            var fund = Fund(now.Fund);
            Add(text["FundInBank", fund], old.Bank, now.Bank);
            Add(text["FundInCash", fund], old.CashBox, now.CashBox);
        }

        Add(text["BuildingPartOfAccount"], before.BankPart, after.BankPart);
        foreach (var now in after.Payers)
        {
            var old = before.Find(now.TenureId, now.Fund);
            var who = text["ApartmentAndPayer", now.Apartment, now.Payers.Count > 0 ? string.Join(text["NameSeparator"], now.Payers) : text["TenureKind." + now.Kind].Value].Value;
            if (now.Fund != OpeningPayerRow.FundOf(now.Kind))
            {
                who += text["ListSeparator"].Value + Fund(now.Fund);
            }

            Add(text["DebtOf", who], old?.Debt, now.Debt);
            if (now.Debt > 0 && old?.Debt > 0 && old.Since != now.Since)
            {
                changes.Add(new(text["DebtSinceOf", who], Day(old.Since), Day(now.Since)));
            }

            Add(text["PrepaymentOf", who], old?.Credit, now.Credit);
        }

        foreach (var now in after.Managers)
        {
            var old = before.Managers.Find(m => m.Fund == now.Fund && m.Term == now.Term);
            Add(now.Manager is { } name ? text["FundOwesNamed", Fund(now.Fund), name] : text["FundOwesManager", Fund(now.Fund)], old?.Amount, now.Amount);
        }

        foreach (var (old, now) in before.Sheet.Zip(after.Sheet))
        {
            Add(text["OpeningBalanceOf", Fund(now.Fund)], old.Balance, now.Balance);
        }

        return changes;

        string Fund(FundCode fund) => text["Fund." + fund].Value;

        string Day(DateOnly? since) => DateText.Format(since ?? after.Opening.StartDate);

        void Add(string what, long? old, long? now)
        {
            if ((old ?? 0) != (now ?? 0))
            {
                changes.Add(new(what, MoneyText.Format(old ?? 0), MoneyText.Format(now ?? 0)));
            }
        }
    }
}
