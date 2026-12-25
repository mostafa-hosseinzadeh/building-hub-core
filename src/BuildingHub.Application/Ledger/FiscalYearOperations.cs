using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using Microsoft.EntityFrameworkCore;
using Building = BuildingHub.Domain.Buildings.Building;
using FundCode = BuildingHub.Domain.Ledger.FundCode;
using JournalEntryKind = BuildingHub.Domain.Ledger.JournalEntryKind;
using Status = BuildingHub.Domain.Ledger.FiscalYearStatus;

namespace BuildingHub.Application.Ledger;

/// <summary>
/// The fiscal years of the building, for its manager (R-0007 FR-5, FR-7): lists them, closes the oldest open one after
/// it ended with one closing entry per fund, reopens the last closed one by reversing those entries, and changes the
/// day later years start on. Closing, reopening and opening years take the building's lock, so they never interleave.
/// </summary>
public sealed class FiscalYearOperations(
    IAppDb db,
    FiscalYears years,
    LedgerPostingService posting,
    ILedgerLocks locks,
    Idempotency idempotency,
    TotpStepUp totp,
    AuditLog audit,
    IRequestContext request,
    TimeProvider clock)
{
    public async Task<FiscalYearsResponse> ListAsync(CancellationToken cancellationToken)
    {
        var building = await db.Buildings.AsNoTracking().SingleAsync(cancellationToken);
        var opened = await db.FiscalYears.AsNoTracking().OrderBy(y => y.StartDate).ToListAsync(cancellationToken);
        var counts = await db.JournalEntries.AsNoTracking().GroupBy(e => e.FiscalYearId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
        var today = building.DateOf(clock.GetUtcNow());
        var oldestOpen = opened.Find(y => y.Status == Status.Open);
        var lastClosed = opened.FindLast(y => y.Status == Status.Closed);
        var items = opened.ConvertAll(y => new FiscalYearItem(
            y.Id,
            y.Label,
            y.StartDate,
            y.EndDate,
            y.Status == Status.Closed ? Contracts.Ledger.FiscalYearStatus.Closed : Contracts.Ledger.FiscalYearStatus.Open,
            !IsInitial(y) && FiscalYear.IsGap(new DateRange(y.StartDate, y.EndDate)),
            y.StartDate <= today && today <= y.EndDate,
            counts.GetValueOrDefault(y.Id),
            y.ClosedAt,
            CanClose: building.IsLive && y == oldestOpen && y.EndDate < today,
            CanReopen: y == lastClosed,
            IsInitial: IsInitial(y)));
        items.AddRange(FiscalYears.NotOpened(opened[^1].EndDate, building, today).Select(p => new FiscalYearItem(
            null,
            FiscalYear.LabelOf(p),
            p.Start,
            p.End,
            p.Start <= today ? Contracts.Ledger.FiscalYearStatus.Open : Contracts.Ledger.FiscalYearStatus.Planned,
            FiscalYear.IsGap(p),
            p.Start <= today && today <= p.End,
            0,
            null,
            CanClose: false,
            CanReopen: false)));

        var start = new FiscalYearStart(building.FiscalYearStartMonth, building.FiscalYearStartDay);
        PlannedFiscalYearStart? planned = null;
        if (items.Find(i => i.IsGap && i.Status == Contracts.Ledger.FiscalYearStatus.Planned) is { } gap)
        {
            planned = new PlannedFiscalYearStart(start.Month, start.Day, gap.StartDate, gap.EndDate.AddDays(1));
            var (month, day) = FiscalYear.StartOf(gap.StartDate);
            start = new FiscalYearStart(month, day);
        }

        items.Reverse();
        return new FiscalYearsResponse(items, start, planned);

        bool IsInitial(FiscalYear year) => year.StartDate <= building.GoLiveDate && building.GoLiveDate <= year.EndDate;
    }

    /// <summary>Closes a year (FR-7): moves the income and expenses of each fund to the fund's balance account with an
    /// entry on the year's last day, then refuses further posting in it.</summary>
    public Task<Result<FiscalYearClosingResponse>> CloseAsync(long id, CloseFiscalYearRequest input, Guid key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return idempotency.RunAsync(
            "ledger.year_close", key, new { id }, token => CloseAsync(id, token), cancellationToken, token => totp.CheckAsync(new SecondFactor(input.TotpCode, input.ApprovalId, ApprovalPurpose.CloseFiscalYear, id), token));
    }

    /// <summary>Opens the last closed year again and reverses its closing entries, with a reason (FR-7).</summary>
    public async Task<Result<FiscalYearClosingResponse>> ReopenAsync(long id, ReopenFiscalYearRequest input, Guid key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<DomainError>();
        var reason = TextRules.RequiredText(input.Reason, JournalEntry.DescriptionMaxLength, "reason", errors);
        return errors.Count > 0
            ? Result.Failure<FiscalYearClosingResponse>(errors)
            : await idempotency.RunAsync(
                "ledger.year_reopen", key, new { id, reason }, token => ReopenAsync(id, reason, token), cancellationToken, token => totp.CheckAsync(new SecondFactor(input.TotpCode, input.ApprovalId, ApprovalPurpose.ReopenFiscalYear, id), token));
    }

    /// <summary>Changes the day fiscal years start on (FR-5), from the end of the last opened year on; the time up to
    /// the first new start becomes the gap-filler period. A change that has not begun is replaced. While the books have not
    /// started, the initial period itself ends before the new start.</summary>
    public async Task<Result<FiscalYearsResponse>> ChangeStartAsync(ChangeFiscalYearStartRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var changed = await db.InTransactionAsync<bool>(
            async token =>
            {
                var (building, gapStart) = await NextStartAsync(token);
                var before = (building.FiscalYearStartMonth, building.FiscalYearStartDay);
                var errors = building.ChangeFiscalYearStart(input.Month, input.Day);
                if (errors.Count > 0)
                {
                    return Result.Failure<bool>(errors);
                }

                if ((building.IsLive ? FiscalYear.StartOf(gapStart) : before) == (input.Month, input.Day))
                {
                    return new DomainError(LedgerErrors.StartUnchanged);
                }

                await years.MoveFirstAsync(building, token);
                Audit("ledger.year_start_changed", building, before, building.IsLive ? gapStart : building.GoLiveDate);
                await db.SaveAsync(token);
                return true;
            },
            cancellationToken);
        return changed.IsSuccess ? await ListAsync(cancellationToken) : Result.Failure<FiscalYearsResponse>(changed.Errors);
    }

    /// <summary>Takes back a change of the start day whose gap-filler period has not started (FR-5).</summary>
    public async Task<Result<FiscalYearsResponse>> CancelStartChangeAsync(CancellationToken cancellationToken)
    {
        var cancelled = await db.InTransactionAsync<bool>(
            async token =>
            {
                var (building, gapStart) = await NextStartAsync(token);
                var before = (building.FiscalYearStartMonth, building.FiscalYearStartDay);
                var start = FiscalYear.StartOf(gapStart);
                if (before == start)
                {
                    return new DomainError(LedgerErrors.NoPlannedChange);
                }

                building.ChangeFiscalYearStart(start.Month, start.Day);
                Audit("ledger.year_start_change_cancelled", building, before, gapStart);
                await db.SaveAsync(token);
                return true;
            },
            cancellationToken);
        return cancelled.IsSuccess ? await ListAsync(cancellationToken) : Result.Failure<FiscalYearsResponse>(cancelled.Errors);
    }

    private async Task<Result<FiscalYearClosingResponse>> CloseAsync(long id, CancellationToken token)
    {
        await locks.LockFiscalYearsAsync(token);
        var all = await db.FiscalYears.OrderBy(y => y.StartDate).ToListAsync(token);
        if (all.Find(y => y.Id == id) is not { } year)
        {
            return new DomainError(Contracts.Errors.ErrorCodes.NotFound);
        }

        var building = await db.Buildings.AsNoTracking().SingleAsync(token);
        var today = building.DateOf(clock.GetUtcNow());
        var refused = !building.IsLive ? LedgerErrors.BooksNotStarted
            : year.Status == Status.Closed ? LedgerErrors.PeriodClosed
            : year.EndDate >= today ? LedgerErrors.YearNotEnded
            : all.Exists(y => y.StartDate < year.StartDate && y.Status == Status.Open) ? LedgerErrors.YearOrder
            : null;
        if (refused is not null)
        {
            return new DomainError(refused);
        }

        // From here on no entry joins the year, so the sums below are final.
        await locks.LockEntryNumbersAsync(id, token);
        var numbers = new List<long>();
        foreach (var draft in await ClosingEntriesAsync(year, token))
        {
            var posted = await posting.PostAsync(draft, token);
            if (!posted.IsSuccess)
            {
                return Result.Failure<FiscalYearClosingResponse>(posted.Errors);
            }

            numbers.Add(posted.Value.Number);
        }

        year.Close(clock.GetUtcNow(), request.UserId!.Value);
        audit.Record("ledger.year_closed", nameof(FiscalYear), id, new { year.Label, year.StartDate, year.EndDate, Entries = numbers });
        await db.SaveAsync(token);
        return new FiscalYearClosingResponse(id, year.Label, Contracts.Ledger.FiscalYearStatus.Closed, numbers);
    }

    private async Task<List<JournalEntryDraft>> ClosingEntriesAsync(FiscalYear year, CancellationToken token)
    {
        var entries = db.JournalEntries.Where(e => e.FiscalYearId == year.Id);
        var sums = await db.JournalLines.AsNoTracking()
            .Join(entries, l => l.JournalEntryId, e => e.Id, (l, _) => l)
            .GroupBy(l => new { l.AccountId, l.FundId })
            .Select(g => new { g.Key.AccountId, g.Key.FundId, Debit = g.Sum(l => l.DebitRials), Credit = g.Sum(l => l.CreditRials) })
            .ToListAsync(token);
        var accounts = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Id, token);
        var funds = await db.Funds.AsNoTracking().ToDictionaryAsync(f => f.Id, f => f.Code, token);
        return
        [
            .. sums
                .Select(s => (Account: accounts[s.AccountId], Fund: funds[s.FundId], Net: Money.FromRials(s.Debit) - Money.FromRials(s.Credit)))
                .Where(s => s.Account.CountsWithinYear && !s.Net.IsZero)
                .GroupBy(s => s.Fund)
                .OrderBy(g => g.Key)
                .Select(g =>
                {
                    var lines = g.OrderBy(s => s.Account.Code, StringComparer.Ordinal).Select(s => Settle(s.Account.Code, g.Key, s.Net)).ToList();
                    var result = Money.Sum(g.Select(s => s.Net));
                    if (!result.IsZero)
                    {
                        // The fund balance takes what the income and expense lines leave over.
                        lines.Add(Settle(ChartOfAccounts.BalanceAccountOf(g.Key), g.Key, -result));
                    }

                    return new JournalEntryDraft(year.EndDate, JournalEntryKind.YearClose, year.Label, lines)
                    {
                        Source = new JournalSource(nameof(FiscalYear), year.Id),
                        AllowsInactiveAccounts = true,
                    };
                }),
        ];
    }

    /// <summary>The line that brings a balance of <paramref name="net"/> (debits less credits) to zero.</summary>
    private static JournalLineDraft Settle(string account, FundCode fund, Money net) =>
        net.IsPositive ? JournalLineDraft.Credit(account, fund, net) : JournalLineDraft.Debit(account, fund, -net);

    private async Task<Result<FiscalYearClosingResponse>> ReopenAsync(long id, string reason, CancellationToken token)
    {
        await locks.LockFiscalYearsAsync(token);
        var all = await db.FiscalYears.OrderBy(y => y.StartDate).ToListAsync(token);
        if (all.Find(y => y.Id == id) is not { } year)
        {
            return new DomainError(Contracts.Errors.ErrorCodes.NotFound);
        }

        var refused = year.Status == Status.Open ? LedgerErrors.YearNotClosed
            : all.Exists(y => y.StartDate > year.StartDate && y.Status == Status.Closed) ? LedgerErrors.YearOrder
            : null;
        if (refused is not null)
        {
            return new DomainError(refused);
        }

        year.Reopen();
        await db.SaveAsync(token);
        var closing = await db.JournalEntries.AsNoTracking().Include(e => e.Lines)
            .Where(e => e.FiscalYearId == id && e.Kind == JournalEntryKind.YearClose && !db.JournalEntries.Any(r => r.ReversesEntryId == e.Id))
            .OrderBy(e => e.Number)
            .ToListAsync(token);
        var codes = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Code, token);
        var funds = await db.Funds.AsNoTracking().ToDictionaryAsync(f => f.Id, f => f.Code, token);
        var numbers = new List<long>();
        foreach (var entry in closing)
        {
            var posted = await posting.PostAsync(
                JournalEntryDraft.ReversalOf(entry, entry.EntryDate, reason, codes, funds) with { AllowsInactiveAccounts = true }, token);
            if (!posted.IsSuccess)
            {
                return Result.Failure<FiscalYearClosingResponse>(posted.Errors);
            }

            numbers.Add(posted.Value.Number);
        }

        audit.Record("ledger.year_reopened", nameof(FiscalYear), id, new { year.Label, year.StartDate, year.EndDate, Reason = reason, Entries = numbers });
        await db.SaveAsync(token);
        return new FiscalYearClosingResponse(id, year.Label, Contracts.Ledger.FiscalYearStatus.Open, numbers);
    }

    /// <summary>The building, tracked, and the day after its last fiscal year, once the years up to today are open. A
    /// period starting then is still ahead.</summary>
    private async Task<(Building Building, DateOnly GapStart)> NextStartAsync(CancellationToken token)
    {
        await locks.LockFiscalYearsAsync(token);
        var building = await db.Buildings.SingleAsync(token);
        if (building.IsLive)
        {
            await years.ForDateAsync(building.DateOf(clock.GetUtcNow()), token);
        }

        return (building, (await db.FiscalYears.MaxAsync(y => y.EndDate, token)).AddDays(1));
    }

    private void Audit(string action, Building building, (int Month, int Day) before, DateOnly gapStart) =>
        audit.Record(action, nameof(Building), building.Id, new
        {
            Before = new { before.Month, before.Day },
            After = new { Month = building.FiscalYearStartMonth, Day = building.FiscalYearStartDay },
            From = gapStart,
        });
}
