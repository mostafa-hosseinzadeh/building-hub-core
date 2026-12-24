using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Application.Treasury;
using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Errors;
using BuildingHub.Domain.Calendar;
using BuildingHub.Domain.Charges;
using BuildingHub.Domain.Common;
using Microsoft.EntityFrameworkCore;
using ChargeBatchState = BuildingHub.Domain.Charges.ChargeBatchState;

namespace BuildingHub.Application.Charges;

/// <summary>Recurring charges (R-0008 FR-10): lines kept once and issued by the manager for each period, at once or as a draft
/// that takes more lines. A period is issued once, unless its charge was reversed.</summary>
public sealed class RecurringCharges(IAppDb db, ChargeBatches batches, ChargeLines lines, ChargeCalculator calculator, TreasuryPosting treasury, AuditLog audit)
{
    /// <summary>All of them in the order they were added, stopped ones included.</summary>
    public async Task<IReadOnlyList<RecurringChargeItem>> ListAsync(CancellationToken cancellationToken) =>
        await DescribeAsync(await All().OrderBy(c => c.Id).ToListAsync(cancellationToken), cancellationToken);

    public async Task<Result<RecurringChargeItem>> GetAsync(long id, CancellationToken cancellationToken) =>
        await All().SingleOrDefaultAsync(c => c.Id == id, cancellationToken) is { } charge
            ? (await DescribeAsync([charge], cancellationToken))[0]
            : new DomainError(ErrorCodes.NotFound);

    public async Task<Result<RecurringChargeItem>> AddAsync(SaveRecurringChargeRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return await SaveAsync(
            async token =>
            {
                var wanted = await lines.CreateAsync(input.Lines, recurring: true, token);
                if (!wanted.IsSuccess)
                {
                    return Result.Failure<RecurringCharge>(wanted.Errors);
                }

                var created = RecurringCharge.Create(input.Name, wanted.Value);
                if (created.IsSuccess)
                {
                    db.RecurringCharges.Add(created.Value);
                    await db.SaveAsync(token);
                    audit.Record("charges.recurring_added", nameof(RecurringCharge), created.Value.Id, Audited(created.Value));
                }

                return created;
            },
            cancellationToken);
    }

    /// <summary>Changes the lines of later periods; charges and drafts made already keep theirs.</summary>
    public async Task<Result<RecurringChargeItem>> UpdateAsync(long id, SaveRecurringChargeRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return await ChangeAsync(
            id,
            async (charge, token) =>
            {
                List<ChargeLine> replaced = [.. charge.Lines];
                var wanted = await lines.CreateAsync(input.Lines, recurring: true, token);
                if (!wanted.IsSuccess)
                {
                    return wanted.Errors;
                }

                var errors = charge.Change(input.Name, wanted.Value);
                if (errors.Count == 0)
                {
                    db.ChargeLines.RemoveRange(replaced);
                }

                return errors;
            },
            "charges.recurring_changed",
            cancellationToken);
    }

    /// <summary>Stops a recurring charge, or takes it up again.</summary>
    public Task<Result<RecurringChargeItem>> SetActiveAsync(long id, bool isActive, CancellationToken cancellationToken) => ChangeAsync(
        id,
        (charge, _) =>
        {
            charge.SetActive(isActive);
            return Task.FromResult<IReadOnlyList<DomainError>>([]);
        },
        isActive ? "charges.recurring_resumed" : "charges.recurring_stopped",
        cancellationToken);

    /// <summary>What issuing it for a period would charge now.</summary>
    public async Task<Result<ChargePreview>> PreviewAsync(long id, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var draft = await DraftAsync(id, null, from, to, cancellationToken);
        return draft.IsSuccess
            ? await lines.PreviewAsync(await calculator.CalculateAsync(draft.Value.Period, draft.Value.Lines, toIssue: false, cancellationToken), cancellationToken)
            : Result.Failure<ChargePreview>(draft.Errors);
    }

    /// <summary>Makes a draft for a period, to add lines that differ from month to month.</summary>
    public async Task<Result<ChargeDetails>> AddDraftAsync(long id, DraftRecurringChargeRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return await batches.SaveAsync(token => AddDraftAsync(id, input.Name, input.From, input.To, token), cancellationToken);
    }

    /// <summary>Issues a period with one action, as it was previewed.</summary>
    public async Task<Result<ChargeDetails>> IssueAsync(long id, IssueRecurringChargeRequest input, Guid key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return await batches.DetailsAsync(
            await batches.PostAsync(
                "charges.recurring_issued",
                key,
                new { id, input },
                async token =>
                {
                    var draft = await AddDraftAsync(id, input.Name, input.From, input.To, token);
                    return draft.IsSuccess
                        ? await batches.IssueAsync(draft.Value, new IssueChargeRequest(input.Fingerprint, input.IssueDate, input.DueDate), token)
                        : Result.Failure<long>(draft.Errors);
                },
                cancellationToken),
            cancellationToken);
    }

    private IQueryable<RecurringCharge> All() => db.RecurringCharges.AsNoTracking().Include(c => c.Lines).ThenInclude(l => l.Apartments);

    private async Task<Result<ChargeBatch>> AddDraftAsync(long id, string? name, DateOnly from, DateOnly to, CancellationToken token)
    {
        var draft = await DraftAsync(id, name, from, to, token);
        if (draft.IsSuccess)
        {
            db.ChargeBatches.Add(draft.Value);
            await db.SaveAsync(token);
            audit.Record("charges.draft_added", nameof(ChargeBatch), draft.Value.Id, ChargeBatches.Audited(draft.Value));
        }

        return draft;
    }

    /// <summary>A draft that is not saved.</summary>
    private async Task<Result<ChargeBatch>> DraftAsync(long id, string? name, DateOnly from, DateOnly to, CancellationToken token)
    {
        if (await All().SingleOrDefaultAsync(c => c.Id == id, token) is not { } charge)
        {
            return new DomainError(ErrorCodes.NotFound);
        }

        if (!charge.IsActive)
        {
            return new DomainError(ChargeErrors.RecurringStopped);
        }

        var draft = ChargeBatch.From(charge, name, from, to);
        return draft.IsSuccess && await batches.IsIssuedAsync(id, draft.Value.Period, token) ? new DomainError(ChargeErrors.PeriodAlreadyIssued) : draft;
    }

    private Task<Result<RecurringChargeItem>> ChangeAsync(
        long id, Func<RecurringCharge, CancellationToken, Task<IReadOnlyList<DomainError>>> change, string action, CancellationToken cancellationToken) => SaveAsync(
        async token =>
        {
            if (await db.RecurringCharges.Include(c => c.Lines).ThenInclude(l => l.Apartments).SingleOrDefaultAsync(c => c.Id == id, token) is not { } charge)
            {
                return new DomainError(ErrorCodes.NotFound);
            }

            var before = Audited(charge);
            var errors = await change(charge, token);
            if (errors.Count > 0)
            {
                return Result.Failure<RecurringCharge>(errors);
            }

            audit.Record(action, nameof(RecurringCharge), id, new { Before = before, After = Audited(charge) });
            return charge;
        },
        cancellationToken);

    private async Task<Result<RecurringChargeItem>> SaveAsync(Func<CancellationToken, Task<Result<RecurringCharge>>> work, CancellationToken cancellationToken)
    {
        var saved = await db.InTransactionAsync(
            async token =>
            {
                await treasury.LockLimitsAsync(token);
                var charge = await work(token);
                if (!charge.IsSuccess)
                {
                    return Result.Failure<long>(charge.Errors);
                }

                await db.SaveAsync(token);
                return Result.Success(charge.Value.Id);
            },
            cancellationToken);
        return saved.IsSuccess ? await GetAsync(saved.Value, cancellationToken) : Result.Failure<RecurringChargeItem>(saved.Errors);
    }

    private async Task<IReadOnlyList<RecurringChargeItem>> DescribeAsync(List<RecurringCharge> charges, CancellationToken cancellationToken)
    {
        var ids = charges.ConvertAll(c => c.Id);
        var made = (await db.ChargeBatches.AsNoTracking()
            .Where(b => b.RecurringChargeId != null && ids.Contains(b.RecurringChargeId.Value) && b.State != ChargeBatchState.Reversed)
            .OrderBy(b => b.PeriodTo).ThenBy(b => b.Id)
            .Select(b => new { ChargeId = b.RecurringChargeId!.Value, b.State, Period = new RecurringChargePeriod(b.Id, b.PeriodFrom, b.PeriodTo) })
            .ToListAsync(cancellationToken)).ToLookup(b => b.ChargeId);
        var today = await treasury.TodayAsync(cancellationToken);
        var described = (await lines.DescribeAsync(charges.SelectMany(c => c.Lines), cancellationToken)).ToDictionary(l => l.Id);
        return [.. charges.Select(c =>
        {
            var next = SolarHijriCalendar.MonthOf(made[c.Id].LastOrDefault() is { } last ? last.Period.To.AddDays(1) : today);
            return new RecurringChargeItem(
                c.Id,
                c.Name,
                c.IsActive,
                [.. c.Lines.OrderBy(l => l.Position).Select(l => described[l.Id])],
                made[c.Id].LastOrDefault(b => b.State == ChargeBatchState.Issued)?.Period,
                [.. made[c.Id].Where(b => b.State == ChargeBatchState.Draft).Select(b => b.Period)],
                next.First,
                next.Last);
        })];
    }

    private static object Audited(RecurringCharge charge) => new { charge.Name, charge.IsActive, Lines = ChargeBatches.Audited(charge.Lines) };
}
