using BuildingHub.Domain.Calendar;
using BuildingHub.Domain.Charges;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;

namespace BuildingHub.Domain.Ledger;

/// <summary>What an opening figure says (R-0032 FR-3, FR-4).</summary>
public enum OpeningFigureKind
{
    /// <summary>A fund's money in the bank account.</summary>
    Bank,

    /// <summary>A fund's money in the cash box.</summary>
    CashBox,

    /// <summary>What a tenure owes a fund.</summary>
    Debt,

    /// <summary>What a tenure paid a fund in advance.</summary>
    Credit,

    /// <summary>What a fund owes a manager, by term.</summary>
    OwedToManager,
}

/// <summary>Whose figure it is: at most one figure has the same kind, fund and tenure or term.</summary>
public sealed record OpeningFigureKey(OpeningFigureKind Kind, FundCode Fund, long? TenureId = null, long? ManagementTermId = null);

/// <summary>A figure as the manager entered it, with the place in the request that a refusal names. Zero says there is
/// none, which only the money of a fund may.</summary>
public sealed record OpeningFigureInput(OpeningFigureKey Key, long Rials, DateOnly? OwedSince, string Field)
{
    /// <summary>What is wrong with the figures by themselves, when the books start on <paramref name="startDay"/>.</summary>
    public static IReadOnlyList<DomainError> Check(IReadOnlyList<OpeningFigureInput> figures, DateOnly startDay)
    {
        ArgumentNullException.ThrowIfNull(figures);
        var errors = new List<DomainError>();
        var seen = new HashSet<OpeningFigureKey>();
        foreach (var figure in figures)
        {
            if (figure.Key.Kind is OpeningFigureKind.Bank or OpeningFigureKind.CashBox)
            {
                if (figure.Rials < 0 || figure.Rials > JournalLine.MaxAmount.Rials)
                {
                    errors.Add(new DomainError(PeopleErrors.OutOfRange, figure.Field + (figure.Key.Kind == OpeningFigureKind.Bank ? ".bank" : ".cashBox")));
                }
            }
            else
            {
                Treasury.TreasuryRules.CheckAmount(figure.Rials, figure.Field + ".amount", errors);
            }

            if (!seen.Add(figure.Key))
            {
                errors.Add(new DomainError(PeopleErrors.Duplicate, figure.Field));
            }

            if (figure.OwedSince is { } since && (since > startDay || !SolarHijriCalendar.IsSupported(since)))
            {
                errors.Add(new DomainError(PeopleErrors.OutOfRange, figure.Field + ".owedSince"));
            }
        }

        // One entry holds a fund, and its lines have a largest amount.
        if (errors.Count == 0 && figures.Sum(f => (decimal)f.Rials) > JournalLine.MaxAmount.Rials)
        {
            errors.Add(new DomainError(PeopleErrors.OutOfRange));
        }

        // The bank and the cash box of a fund are entered together, so a fund given twice is reported once.
        return [.. errors.Distinct()];
    }
}

/// <summary>The opening balances of the building's books (<c>Ledger.OpeningBalances</c>, R-0032), one per building: a draft
/// until they are confirmed, which posts one entry per fund. Afterwards they change only by corrections, each with its own
/// entries.</summary>
public sealed class OpeningBalances : TrackedEntity, ITenantOwned
{
    private readonly List<OpeningFigure> _figures = [];

    private OpeningBalances()
    {
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    /// <summary>Null while they are a draft.</summary>
    public DateTimeOffset? ConfirmedAt { get; private set; }

    public long? ConfirmedByUserId { get; private set; }

    /// <summary>The bank account that held the opening money: its building's part equals the bank amounts of all funds
    /// (FR-4). Null while they are a draft, or without a bank account.</summary>
    public long? BankAccountId { get; private set; }

    public IReadOnlyCollection<OpeningFigure> Figures => _figures;

    /// <summary>What the funds have in the bank together.</summary>
    public Money BankTotal => Money.Sum(_figures.Where(f => f.Kind == OpeningFigureKind.Bank).Select(f => f.Amount));

    public static OpeningBalances Start() => new();

    /// <summary>Replaces the figures by valid ones (<see cref="OpeningFigureInput.Check"/>). A figure that stays keeps its
    /// row.</summary>
    public void Fill(IReadOnlyList<OpeningFigureInput> figures)
    {
        ArgumentNullException.ThrowIfNull(figures);
        var wanted = figures.Where(f => f.Rials > 0).ToDictionary(f => f.Key);
        _figures.RemoveAll(f => !wanted.ContainsKey(f.Key));
        var known = _figures.ToDictionary(f => f.Key);
        foreach (var figure in wanted.Values)
        {
            if (known.TryGetValue(figure.Key, out var row))
            {
                row.Change(figure);
            }
            else
            {
                _figures.Add(OpeningFigure.Of(figure));
            }
        }
    }

    public void Confirm(DateTimeOffset now, long userId, long? bankAccountId)
    {
        if (ConfirmedAt is not null)
        {
            throw new InvalidOperationException("The opening balances are confirmed already.");
        }

        (ConfirmedAt, ConfirmedByUserId, BankAccountId) = (now, userId, bankAccountId);
    }

    /// <summary>Names the bank account when a correction enters money in the bank for the first time.</summary>
    public void HeldIn(long bankAccountId) => BankAccountId ??= bankAccountId;

    /// <summary>The opening balance sheet: each fund that has figures (FR-5).</summary>
    public IReadOnlyList<OpeningFundSheet> Sheet() =>
        [.. _figures.GroupBy(f => f.Fund).OrderBy(g => g.Key).Select(g => new OpeningFundSheet(
            g.Key,
            Sum(g, OpeningFigureKind.Bank),
            Sum(g, OpeningFigureKind.CashBox),
            Sum(g, OpeningFigureKind.Debt),
            Sum(g, OpeningFigureKind.Credit),
            Sum(g, OpeningFigureKind.OwedToManager)))];

    /// <summary>The opening entry of a fund on the start day (docs/domain/README.md), or null when it has no figures.
    /// <paramref name="kinds"/> has the kind of every tenure.</summary>
    public JournalEntryDraft? Draft(FundCode fund, DateOnly startDay, IReadOnlyDictionary<long, TenureKind> kinds, string description)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        if (Sheet().SingleOrDefault(s => s.Fund == fund) is not { } sheet)
        {
            return null;
        }

        var lines = _figures.Where(f => f.Fund == fund).OrderBy(f => f.Kind).ThenBy(f => f.Id).Select(f => f.Kind switch
        {
            OpeningFigureKind.Bank => JournalLineDraft.Debit(ChartOfAccounts.Bank, fund, f.Amount),
            OpeningFigureKind.CashBox => JournalLineDraft.Debit(ChartOfAccounts.CashBox, fund, f.Amount),
            OpeningFigureKind.Debt => JournalLineDraft.Debit(
                IsOwner(f) ? ChartOfAccounts.ReceivableFromOwners : ChartOfAccounts.ReceivableFromResidents, fund, f.Amount, f.TenureId),
            OpeningFigureKind.Credit => JournalLineDraft.Credit(
                IsOwner(f) ? ChartOfAccounts.AdvancesFromOwners : ChartOfAccounts.AdvancesFromResidents, fund, f.Amount, f.TenureId),
            _ => JournalLineDraft.Credit(ChartOfAccounts.PayableToManager, fund, f.Amount, managementTermId: f.ManagementTermId),
        }).ToList();
        if (!sheet.Balance.IsZero)
        {
            lines.Add(sheet.Balance.IsPositive
                ? JournalLineDraft.Credit(ChartOfAccounts.OpeningBalances, fund, sheet.Balance)
                : JournalLineDraft.Debit(ChartOfAccounts.OpeningBalances, fund, -sheet.Balance));
        }

        return new JournalEntryDraft(startDay, JournalEntryKind.Opening, description, lines) { Source = new JournalSource(nameof(OpeningBalances), Id) };

        bool IsOwner(OpeningFigure figure) => kinds[figure.TenureId!.Value] == TenureKind.Ownership;
    }

    /// <summary>The debts to make when the figures are confirmed.</summary>
    public IReadOnlyList<Obligation> Debts(DateOnly startDay) =>
        [.. _figures.Where(f => f.Kind == OpeningFigureKind.Debt).Select(f => Obligation.OfOpening(f, startDay))];

    /// <summary>Brings the opening debts in line with corrected figures (FR-9) and gives the new ones. A debt of which more was
    /// paid than it would be changes nothing and is given in <paramref name="paid"/>.</summary>
    public IReadOnlyList<Obligation> CorrectDebts(IReadOnlyList<Obligation> debts, DateOnly startDay, out IReadOnlyList<Obligation> paid)
    {
        ArgumentNullException.ThrowIfNull(debts);
        var figures = _figures.Where(f => f.Kind == OpeningFigureKind.Debt).ToDictionary(f => (f.TenureId!.Value, f.Fund));
        paid = [.. debts.Where(d => d.Paid > (figures.GetValueOrDefault((d.TenureId, d.Fund))?.Amount ?? Money.Zero))];
        if (paid.Count > 0)
        {
            return [];
        }

        foreach (var debt in debts)
        {
            if (figures.Remove((debt.TenureId, debt.Fund), out var figure))
            {
                debt.Correct(figure, startDay);
            }
            else
            {
                debt.Cancel();
            }
        }

        return [.. figures.Values.Select(f => Obligation.OfOpening(f, startDay))];
    }

    private static Money Sum(IEnumerable<OpeningFigure> figures, OpeningFigureKind kind) => Money.Sum(figures.Where(f => f.Kind == kind).Select(f => f.Amount));
}

/// <summary>One figure of the opening balances (<c>Ledger.OpeningFigure</c>).</summary>
public sealed class OpeningFigure : TrackedEntity, ITenantOwned
{
    private OpeningFigure()
    {
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long OpeningBalancesId { get; private set; }

    public OpeningFigureKind Kind { get; private set; }

    public FundCode Fund { get; private set; }

    /// <summary>Set exactly on debts and credits.</summary>
    public long? TenureId { get; private set; }

    /// <summary>Set exactly on what is owed to managers.</summary>
    public long? ManagementTermId { get; private set; }

    /// <summary>In rials; use <see cref="Amount"/> in code.</summary>
    public long AmountRials { get; private set; }

    /// <summary>The day since when a debt is owed, or null for the start day.</summary>
    public DateOnly? OwedSince { get; private set; }

    public Money Amount => Money.FromRials(AmountRials);

    public OpeningFigureKey Key => new(Kind, Fund, TenureId, ManagementTermId);

    internal static OpeningFigure Of(OpeningFigureInput input) => new()
    {
        Kind = input.Key.Kind,
        Fund = input.Key.Fund,
        TenureId = input.Key.TenureId,
        ManagementTermId = input.Key.ManagementTermId,
        AmountRials = input.Rials,
        OwedSince = input.OwedSince,
    };

    internal void Change(OpeningFigureInput input) => (AmountRials, OwedSince) = (input.Rials, input.OwedSince);
}

/// <summary>A fund in the opening balance sheet (R-0032 FR-5).</summary>
public sealed record OpeningFundSheet(FundCode Fund, Money Bank, Money CashBox, Money Debts, Money Credits, Money OwedToManagers)
{
    /// <summary>The fund's opening balance; below zero when it owes more than it has.</summary>
    public Money Balance => Bank + CashBox + Debts - Credits - OwedToManagers;
}
