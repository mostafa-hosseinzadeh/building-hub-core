using BuildingHub.Domain.Calendar;
using BuildingHub.Domain.Charges.Allocation;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Rules;
using BuildingHub.Domain.Treasury;

namespace BuildingHub.Domain.Charges;

public enum ChargeBatchState
{
    Draft,
    Issued,
    Reversed,
}

/// <summary>A line of a charge with everything issuing it needs: the category that says where it is posted, the version
/// it follows, and its shares.</summary>
public sealed record AllocatedLine(ChargeLine Line, CostCategory Category, string IncomeAccount, RuleVersion? Version, LineAllocation Allocation);

/// <summary>
/// Costs of a period that are split among the apartments (<c>Charges.ChargeBatch</c>, R-0008 FR-1, FR-9). The manager
/// changes a draft freely. Issuing makes the debts and one journal entry and fixes it; after that it is only reversed, as
/// a whole.
/// </summary>
public sealed class ChargeBatch : TrackedEntity, ITenantOwned, ITreasuryRecord
{
    public const int NameMaxLength = 120;

    /// <summary>The longest period, a leap year.</summary>
    public const int MaxDays = 366;

    private readonly List<ChargeLine> _lines = [];

    private ChargeBatch()
    {
        Name = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public string Name { get; private set; }

    public DateOnly PeriodFrom { get; private set; }

    /// <summary>The last day, inclusive.</summary>
    public DateOnly PeriodTo { get; private set; }

    public DateRange Period => new(PeriodFrom, PeriodTo);

    public ChargeBatchState State { get; private set; }

    /// <summary>The recurring charge it was made from.</summary>
    public long? RecurringChargeId { get; private set; }

    /// <summary>The date of its journal entry; null for a draft, like the next three.</summary>
    public DateOnly? IssueDate { get; private set; }

    public DateOnly? DueDate { get; private set; }

    /// <summary>Everything its tenures owe: shares, rounding and buffers.</summary>
    public Money? Total { get; private set; }

    /// <inheritdoc/>
    public long? JournalEntryId { get; private set; }

    public IReadOnlyCollection<ChargeLine> Lines => _lines;

    public static Result<ChargeBatch> Create(string? name, DateOnly from, DateOnly to, IReadOnlyList<ChargeLine> lines)
    {
        var batch = new ChargeBatch();
        var errors = batch.Change(name, from, to, lines);
        return errors.Count == 0 ? batch : Result.Failure<ChargeBatch>(errors);
    }

    /// <summary>A draft with the lines of <paramref name="source"/> for a period (FR-10). Without a
    /// <paramref name="name"/> it is named after the recurring charge, with the month when the period is one.</summary>
    public static Result<ChargeBatch> From(RecurringCharge source, string? name, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(source);
        var errors = CheckPeriod(from, to);
        if (errors.Count > 0)
        {
            return Result.Failure<ChargeBatch>(errors);
        }

        var created = Create(
            string.IsNullOrWhiteSpace(name) ? NameFor(source.Name, new DateRange(from, to)) : name, from, to, [.. source.Lines.Select(l => l.Copy())]);
        if (created.IsSuccess)
        {
            created.Value.RecurringChargeId = source.Id;
        }

        return created;
    }

    /// <summary>The errors of a period, on <c>from</c> and <c>to</c>.</summary>
    public static IReadOnlyList<DomainError> CheckPeriod(DateOnly from, DateOnly to)
    {
        var errors = new List<DomainError>();
        DatedPeriod.Validate(from, to, "to", errors);
        if (errors.Count == 0 && !SolarHijriCalendar.IsSupported(from))
        {
            errors.Add(new DomainError(PeopleErrors.OutOfRange, "from"));
        }

        if (errors.Count == 0 && (!SolarHijriCalendar.IsSupported(to) || new DateRange(from, to).Days > MaxDays))
        {
            errors.Add(new DomainError(PeopleErrors.OutOfRange, "to"));
        }

        return errors;
    }

    /// <summary>Changes a draft and replaces its lines; nothing changes when there are errors.</summary>
    public IReadOnlyList<DomainError> Change(string? name, DateOnly from, DateOnly to, IReadOnlyList<ChargeLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (State != ChargeBatchState.Draft)
        {
            return [new DomainError(ChargeErrors.BatchIssued)];
        }

        var errors = new List<DomainError>();
        var cleaned = TextRules.RequiredText(name, NameMaxLength, "name", errors);
        errors.AddRange(CheckPeriod(from, to));
        if (errors.Count == 0)
        {
            (Name, PeriodFrom, PeriodTo) = (cleaned, from, to);
            _lines.Clear();
            _lines.AddRange(lines);
        }

        return errors;
    }

    /// <summary>
    /// Issues the draft (FR-9): fixes the lines, puts the versions they follow in use, and answers the debts. Post
    /// <see cref="Draft"/> with them in the same transaction. The issue date is not after <paramref name="today"/>.
    /// </summary>
    public Result<IReadOnlyList<Obligation>> Issue(DateOnly issueDate, DateOnly dueDate, DateOnly today, IReadOnlyList<AllocatedLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (State != ChargeBatchState.Draft)
        {
            return new DomainError(ChargeErrors.BatchIssued);
        }

        var errors = new List<DomainError>();
        if (issueDate > today)
        {
            errors.Add(new DomainError(PeopleErrors.OutOfRange, "issueDate"));
        }

        if (dueDate < issueDate)
        {
            errors.Add(new DomainError(PeopleErrors.EndBeforeStart, "dueDate"));
        }

        if (errors.Count > 0)
        {
            return Result.Failure<IReadOnlyList<Obligation>>(errors);
        }

        if (!lines.Select(l => l.Line).ToHashSet().SetEquals(_lines) || lines.Any(l => !l.Allocation.IsSuccess))
        {
            throw new InvalidOperationException("Every line of the charge is issued with its shares.");
        }

        foreach (var line in lines)
        {
            if (line.Version is { } version)
            {
                version.Use(PeriodTo);
                line.Line.Follow(version);
            }
        }

        List<Obligation> debts = [.. lines.SelectMany(l => l.Allocation.Shares.SelectMany(s => Obligation.Of(l, s, dueDate)))];
        (State, IssueDate, DueDate, Total) = (ChargeBatchState.Issued, issueDate, dueDate, Money.Sum(debts.Select(d => d.Amount)));
        return debts;
    }

    /// <summary>The entry of the standard table: each tenure's receivable per fund and block, against the income of the
    /// categories, the rounding differences and the collection buffer.</summary>
    public JournalEntryDraft Draft(IReadOnlyList<AllocatedLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var buffers = FundCode.ShortfallCoverage;
        var debits = lines
            .SelectMany(l => l.Allocation.Shares.SelectMany(s => new[]
            {
                (Share: s, l.Category.Fund, l.Line.BlockId, Amount: s.Charged),
                (Share: s, Fund: buffers, l.Line.BlockId, Amount: s.Buffer),
            }))
            .Where(d => d.Amount.IsPositive)
            .GroupBy(d => (d.Share.TenureId, d.Share.TenureKind, d.Fund, d.BlockId))
            .Select(g => JournalLineDraft.Debit(
                g.Key.TenureKind == TenureKind.Ownership ? ChartOfAccounts.ReceivableFromOwners : ChartOfAccounts.ReceivableFromResidents,
                g.Key.Fund,
                Money.Sum(g.Select(d => d.Amount)),
                g.Key.TenureId,
                blockId: g.Key.BlockId));
        var credits = lines
            .SelectMany(l => new[]
            {
                (Account: l.IncomeAccount, l.Category.Fund, l.Line.BlockId, Amount: l.Allocation.Total),
                (Account: ChartOfAccounts.RoundingDifferences, l.Category.Fund, l.Line.BlockId, Amount: l.Allocation.TotalRounding),
                (Account: ChartOfAccounts.BufferContributions, Fund: buffers, l.Line.BlockId, Amount: l.Allocation.TotalBuffer),
            })
            .Where(c => c.Amount.IsPositive)
            .GroupBy(c => (c.Account, c.Fund, c.BlockId))
            .Select(g => JournalLineDraft.Credit(g.Key.Account, g.Key.Fund, Money.Sum(g.Select(c => c.Amount)), blockId: g.Key.BlockId));
        return new JournalEntryDraft(IssueDate!.Value, JournalEntryKind.Charge, Name, [.. debits, .. credits]);
    }

    /// <inheritdoc/>
    public void PostedAs(long journalEntryId) => JournalEntryId = journalEntryId;

    /// <summary>Marks the charge as reversed and cancels its debts, all of them (FR-9). The caller posts the reversing entry
    /// and refuses it while payments are allocated to a debt (AC-6).</summary>
    public void Reverse(IEnumerable<Obligation> debts)
    {
        ArgumentNullException.ThrowIfNull(debts);
        if (State != ChargeBatchState.Issued)
        {
            throw new InvalidOperationException("Only an issued charge is reversed.");
        }

        foreach (var debt in debts)
        {
            debt.Cancel();
        }

        State = ChargeBatchState.Reversed;
    }

    private static string NameFor(string name, DateRange period) =>
        SolarHijriCalendar.MonthOf(period.Start) == (period.Start, period.End) ? $"{name} {SolarHijriCalendar.FromGregorian(period.Start).ToString()[..7]}" : name;
}
