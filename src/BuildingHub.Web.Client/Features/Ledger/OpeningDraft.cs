using System.Globalization;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.People;

namespace BuildingHub.Web.Client.Features.Ledger;

/// <summary>What a fund has in the bank and in the cash box on the start day (R-0032 FR-4).</summary>
public sealed class OpeningMoneyRow(FundCode fund)
{
    public FundCode Fund { get; } = fund;

    public long? Bank { get; set; }

    public long? CashBox { get; set; }
}

/// <summary>What a payer owes a fund, or paid it in advance (R-0032 FR-3).</summary>
public sealed class OpeningPayerRow(long tenureId, string apartment, TenureKind kind, IReadOnlyList<string> payers, FundCode fund)
{
    public long TenureId { get; } = tenureId;

    public string Apartment { get; } = apartment;

    public TenureKind Kind { get; } = kind;

    public IReadOnlyList<string> Payers { get; } = payers;

    public FundCode Fund { get; } = fund;

    public long? Debt { get; set; }

    /// <summary>Null for the start day.</summary>
    public DateOnly? Since { get; set; }

    public long? Credit { get; set; }

    /// <summary>What was paid of the debt already; a correction does not go below it (FR-9).</summary>
    public long Paid { get; init; }

    public static OpeningPayerRow From(TenureSummary tenure, FundCode? fund = null)
    {
        ArgumentNullException.ThrowIfNull(tenure);
        return new(
            tenure.Id,
            tenure.ApartmentNumber,
            tenure.Kind,
            tenure.Kind == TenureKind.Ownership ? [.. tenure.CoOwners.Select(c => c.DisplayName)] : tenure.ContactPartyName is { } contact ? [contact] : [],
            fund ?? FundOf(tenure.Kind));
    }

    /// <summary>The fund a payer usually owes.</summary>
    public static FundCode FundOf(TenureKind kind) => kind == TenureKind.Ownership ? FundCode.Owner : FundCode.ResidentOperating;
}

/// <summary>What a fund owes a manager, by term (R-0032 FR-4). <c>Term</c> is null for the active manager while it is not
/// known.</summary>
public sealed class OpeningManagerRow(long? term, string? manager, FundCode fund)
{
    public long? Term { get; } = term;

    public string? Manager { get; } = manager;

    public FundCode Fund { get; } = fund;

    public long? Amount { get; set; }
}

/// <summary>The opening figures as the manager writes them (R-0032), all on one page: a draft before the books start, or a
/// correction afterwards.</summary>
public sealed class OpeningDraft
{
    private readonly string _saved;
    private readonly bool _bankWasEmpty;

    /// <summary>Starts from the figures there are. Every apartment has a row for who pays there on the start day: the
    /// resident, or the owner where nobody lives. <paramref name="tenures"/> are in the order of the apartments.</summary>
    public OpeningDraft(OpeningBalancesResponse opening, IReadOnlyList<TenureSummary> tenures, long? activeTerm)
    {
        ArgumentNullException.ThrowIfNull(opening);
        ArgumentNullException.ThrowIfNull(tenures);
        Opening = opening;
        Money = [.. Enum.GetValues<FundCode>().Select(f => opening.Funds.FirstOrDefault(i => i.Fund == f) is { } item
            ? new OpeningMoneyRow(f) { Bank = NullIfZero(item.Bank), CashBox = NullIfZero(item.CashBox) }
            : new OpeningMoneyRow(f))];

        Payers = [.. tenures.Where(t => IsActiveOn(t, opening.StartDate)).GroupBy(t => t.ApartmentId)
            .Select(g => OpeningPayerRow.From(g.FirstOrDefault(t => t.Kind == TenureKind.Residency) ?? g.First()))];
        foreach (var item in opening.Debts.Concat(opening.Credits))
        {
            if (Find(item.TenureId, item.Fund) is null || item.Paid > 0)
            {
                Put(new OpeningPayerRow(item.TenureId, item.Apartment, item.TenureKind, item.Payers, item.Fund) { Paid = item.Paid });
            }
        }

        foreach (var debt in opening.Debts)
        {
            var row = Find(debt.TenureId, debt.Fund)!;
            (row.Debt, row.Since) = (debt.Amount, debt.OwedSince == opening.StartDate ? null : debt.OwedSince);
        }

        foreach (var credit in opening.Credits)
        {
            Find(credit.TenureId, credit.Fund)!.Credit = credit.Amount;
        }

        Managers = [.. Treasury.TreasuryText.SpendingFunds.Select(f => new OpeningManagerRow(activeTerm, null, f))];
        foreach (var owed in opening.OwedToManagers)
        {
            var row = Managers.Find(m => m.Fund == owed.Fund && m.Term == owed.ManagementTermId);
            if (row is null)
            {
                row = new OpeningManagerRow(owed.ManagementTermId, owed.ManagementTermId == activeTerm ? null : owed.Manager, owed.Fund);
                Managers.Add(row);
            }

            row.Amount = owed.Amount;
        }

        BankPart = opening.BankBuildingBalance;
        _bankWasEmpty = BankTotal == 0;
        _saved = Text();
    }

    /// <summary>The figures the draft started from.</summary>
    public OpeningBalancesResponse Opening { get; }

    public IReadOnlyList<OpeningMoneyRow> Money { get; }

    public List<OpeningPayerRow> Payers { get; }

    public List<OpeningManagerRow> Managers { get; }

    /// <summary>The building's part of the bank account's opening balance; null without an account. Only a correction
    /// changes it here.</summary>
    public long? BankPart { get; set; }

    public bool IsCorrection => Opening.Status != OpeningBalancesStatus.Draft;

    public bool IsDirty => Text() != _saved;

    public long BankTotal => Money.Sum(m => m.Bank ?? 0);

    /// <summary>The building's part less what the funds have in the bank; has to be zero (R-0032 AC-2). An account that was
    /// added after the start holds nothing of the opening money.</summary>
    public long BankDifference => IsCorrection && _bankWasEmpty && BankTotal == 0 && BankPart == Opening.BankBuildingBalance ? 0 : (BankPart ?? 0) - BankTotal;

    /// <summary>The opening balance sheet of what is written now (FR-5), with every fund.</summary>
    public IReadOnlyList<OpeningFundItem> Sheet => [.. Money.Select(m =>
    {
        var payers = Payers.Where(p => p.Fund == m.Fund).ToList();
        var (bank, cash) = (m.Bank ?? 0, m.CashBox ?? 0);
        var (debts, credits) = (payers.Sum(p => p.Debt ?? 0), payers.Sum(p => p.Credit ?? 0));
        var owed = Managers.Where(o => o.Fund == m.Fund).Sum(o => o.Amount ?? 0);
        return new OpeningFundItem(m.Fund, bank, cash, debts, credits, owed, bank + cash + debts - credits - owed, null);
    })];

    /// <summary>Whether every figure can be sent. The page says at each field what is wrong.</summary>
    public bool IsValid =>
        Money.All(m => m.Bank is null or >= 0 && m.CashBox is null or >= 0)
        && Payers.TrueForAll(p => p.Debt is null or >= 0 && p.Credit is null or >= 0 && !IsBelowPaid(p) && !IsLate(p) && !HasOnlyDate(p))
        && Managers.TrueForAll(m => m.Amount is null or >= 0)
        && BankPart is null or >= 0;

    public static bool IsBelowPaid(OpeningPayerRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return (row.Debt ?? 0) < row.Paid;
    }

    public bool IsLate(OpeningPayerRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Since > Opening.StartDate;
    }

    /// <summary>A day without a debt would be lost.</summary>
    public static bool HasOnlyDate(OpeningPayerRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row is { Since: not null, Debt: null or 0 };
    }

    public OpeningPayerRow? Find(long tenureId, FundCode fund) => Payers.Find(p => p.TenureId == tenureId && p.Fund == fund);

    /// <summary>Adds a row after the others of its apartment, or takes the place of the one for the same payer and fund.</summary>
    public void Put(OpeningPayerRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (Payers.FindIndex(p => p.TenureId == row.TenureId && p.Fund == row.Fund) is >= 0 and var same)
        {
            Payers[same] = row;
        }
        else if (Payers.FindLastIndex(p => p.Apartment == row.Apartment) is >= 0 and var last)
        {
            Payers.Insert(last + 1, row);
        }
        else
        {
            Payers.Add(row);
        }
    }

    // The server names a figure by its place among the ones sent.
    public string FieldOf(OpeningMoneyRow row) => $"money[{Money.ToList().IndexOf(row)}]";

    public string DebtField(OpeningPayerRow row) => $"debts[{SentDebts.IndexOf(row)}]";

    public string CreditField(OpeningPayerRow row) => $"credits[{SentCredits.IndexOf(row)}]";

    public string FieldOf(OpeningManagerRow row) => $"owedToManagers[{SentManagers.IndexOf(row)}]";

    public OpeningFigures ToFigures() => new(
        [.. Money.Select(m => new OpeningFundMoney(m.Fund, m.Bank ?? 0, m.CashBox ?? 0))],
        [.. SentDebts.Select(p => new OpeningDebt(p.TenureId, p.Debt!.Value, p.Fund, p.Since))],
        [.. SentCredits.Select(p => new OpeningCredit(p.TenureId, p.Credit!.Value, p.Fund))],
        [.. SentManagers.Select(m => new OpeningOwedToManager(m.Fund, m.Amount!.Value, m.Term))]);

    private List<OpeningPayerRow> SentDebts => [.. Payers.Where(p => p.Debt is not (null or 0))];

    private List<OpeningPayerRow> SentCredits => [.. Payers.Where(p => p.Credit is not (null or 0))];

    private List<OpeningManagerRow> SentManagers => [.. Managers.Where(m => m.Amount is not (null or 0))];

    public static bool IsActiveOn(TenureSummary tenure, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(tenure);
        return tenure.FromDate <= day && (tenure.ToDate is null || tenure.ToDate >= day);
    }

    private static long? NullIfZero(long amount) => amount == 0 ? null : amount;

    /// <summary>Everything written, to tell whether it changed. Rows without a figure do not count.</summary>
    private string Text() => string.Join('|',
    [
        .. Money.Select(m => string.Create(CultureInfo.InvariantCulture, $"{m.Bank ?? 0};{m.CashBox ?? 0}")),
        .. Payers.Where(p => p.Debt is not (null or 0) || p.Credit is not (null or 0) || p.Since is not null).OrderBy(p => p.TenureId).ThenBy(p => p.Fund)
            .Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.TenureId};{p.Fund};{p.Debt ?? 0};{p.Since:yyyy-MM-dd};{p.Credit ?? 0}")),
        .. SentManagers.OrderBy(m => m.Term).ThenBy(m => m.Fund).Select(m => string.Create(CultureInfo.InvariantCulture, $"{m.Term};{m.Fund};{m.Amount}")),
        string.Create(CultureInfo.InvariantCulture, $"{BankPart}"),
    ]);
}
