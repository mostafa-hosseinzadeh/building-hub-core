using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Buildings;
using BuildingHub.Application.Common;
using BuildingHub.Application.Treasury;
using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Domain.Charges;
using BuildingHub.Domain.Common;
using Microsoft.EntityFrameworkCore;
using ChargeBatchState = BuildingHub.Domain.Charges.ChargeBatchState;

namespace BuildingHub.Application.Charges;

/// <summary>Which charges to list. <paramref name="FiscalYearId"/> is the year the period starts in; <paramref name="BlockId"/>
/// keeps charges with a line for that block, <paramref name="WholeBuilding"/> those with a line for the whole
/// building.</summary>
public sealed record ChargeFilter(long? FiscalYearId, Contracts.Charges.ChargeBatchState? State, long? BlockId, bool WholeBuilding, long? RecurringChargeId);

/// <summary>
/// Charges (R-0008 FR-1, FR-8, FR-9): a draft the manager changes and previews, then issues and may reverse as a whole.
/// Every change takes the building's lock first, so what is issued is what was checked: no line, apartment block or cost
/// category changes in between.
/// </summary>
public sealed class ChargeBatches(
    IAppDb db, ChargeLines lines, ChargeCalculator calculator, TreasuryPosting treasury, Idempotency idempotency, AuditLog audit, IUserAccounts users)
{
    /// <summary>Charges, the latest made first, or sorted by <c>period</c> or <c>due</c>.</summary>
    public async Task<Result<PagedList<ChargeItem>>> ListAsync(
        ChargeFilter filter, string? sort, string? dir, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var parsed = ListQuery.Parse(sort, dir, page, pageSize, "period", "due");
        if (!parsed.IsSuccess)
        {
            return Result.Failure<PagedList<ChargeItem>>(parsed.Errors);
        }

        var query = parsed.Value;
        var state = (ChargeBatchState?)(int?)filter.State;
        var batches = db.ChargeBatches.AsNoTracking()
            .Where(b => (filter.FiscalYearId == null || db.FiscalYears.Any(y => y.Id == filter.FiscalYearId && y.StartDate <= b.PeriodFrom && b.PeriodFrom <= y.EndDate))
                && (state == null || b.State == state)
                && (filter.BlockId == null || b.Lines.Any(l => l.BlockId == filter.BlockId))
                && (!filter.WholeBuilding || b.Lines.Any(l => l.BlockId == null))
                && (filter.RecurringChargeId == null || b.RecurringChargeId == filter.RecurringChargeId));
        var sorted = (query.Sort, query.Descending) switch
        {
            ("period", true) => batches.OrderByDescending(b => b.PeriodFrom).ThenByDescending(b => b.Id),
            ("period", false) => batches.OrderBy(b => b.PeriodFrom).ThenBy(b => b.Id),
            ("due", true) => batches.OrderByDescending(b => b.DueDate).ThenByDescending(b => b.Id),
            ("due", false) => batches.OrderBy(b => b.DueDate).ThenBy(b => b.Id),
            (_, true) => batches.OrderByDescending(b => b.Id),
            (_, false) => batches.OrderBy(b => b.Id),
        };
        var total = await batches.CountAsync(cancellationToken);
        var rows = await sorted.Skip(query.Skip).Take(query.PageSize).Include(b => b.Lines).ToListAsync(cancellationToken);
        return new PagedList<ChargeItem>(await DescribeAsync(rows, cancellationToken), query.Page, query.PageSize, total);
    }

    public async Task<Result<ChargeDetails>> GetAsync(long id, CancellationToken cancellationToken)
    {
        if (await FindAsync(db.ChargeBatches.AsNoTracking(), id, cancellationToken) is not { } batch)
        {
            return new DomainError(ErrorCodes.NotFound);
        }

        return new ChargeDetails(
            (await DescribeAsync([batch], cancellationToken))[0], await lines.DescribeAsync(batch.Lines, cancellationToken), await IssuedAsync(batch, cancellationToken));
    }

    public async Task<Result<ChargeDetails>> AddAsync(SaveChargeRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return await SaveAsync(
            async token =>
            {
                var wanted = await lines.CreateAsync(input.Lines, recurring: false, token);
                var created = ChargeBatch.Create(input.Name, input.From, input.To, wanted.IsSuccess ? wanted.Value : []);
                if (!wanted.IsSuccess || !created.IsSuccess)
                {
                    return Result.Failure<ChargeBatch>([.. created.Errors, .. wanted.Errors]);
                }

                db.ChargeBatches.Add(created.Value);
                await db.SaveAsync(token);
                audit.Record("charges.draft_added", nameof(ChargeBatch), created.Value.Id, Audited(created.Value));
                return created;
            },
            cancellationToken);
    }

    /// <summary>Changes a draft; its lines become the ones given.</summary>
    public async Task<Result<ChargeDetails>> UpdateAsync(long id, SaveChargeRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return await SaveAsync(
            async token =>
            {
                var batch = await DraftAsync(id, token);
                if (!batch.IsSuccess)
                {
                    return batch;
                }

                var before = Audited(batch.Value);
                List<ChargeLine> replaced = [.. batch.Value.Lines];
                var wanted = await lines.CreateAsync(input.Lines, recurring: false, token);
                IReadOnlyList<DomainError> errors = wanted.IsSuccess
                    ? batch.Value.Change(input.Name, input.From, input.To, wanted.Value)
                    : [.. ChargeBatch.Create(input.Name, input.From, input.To, []).Errors, .. wanted.Errors];
                if (errors.Count > 0)
                {
                    return Result.Failure<ChargeBatch>(errors);
                }

                db.ChargeLines.RemoveRange(replaced);
                audit.Record("charges.draft_changed", nameof(ChargeBatch), id, new { Before = before, After = Audited(batch.Value) });
                return batch;
            },
            cancellationToken);
    }

    /// <summary>Deletes a draft, and answers it as it was.</summary>
    public Task<Result<ChargeItem>> DeleteAsync(long id, CancellationToken cancellationToken) => db.InTransactionAsync(
        async token =>
        {
            await treasury.LockLimitsAsync(token);
            var batch = await DraftAsync(id, token);
            if (!batch.IsSuccess)
            {
                return Result.Failure<ChargeItem>(batch.Errors);
            }

            var item = (await DescribeAsync([batch.Value], token))[0];
            db.ChargeBatches.Remove(batch.Value);
            audit.Record("charges.draft_deleted", nameof(ChargeBatch), id, Audited(batch.Value));
            await db.SaveAsync(token);
            return Result.Success(item);
        },
        cancellationToken);

    /// <summary>What issuing the draft would charge now (FR-8).</summary>
    public async Task<Result<ChargePreview>> PreviewAsync(long id, CancellationToken cancellationToken)
    {
        if (await FindAsync(db.ChargeBatches.AsNoTracking(), id, cancellationToken) is not { } batch)
        {
            return new DomainError(ErrorCodes.NotFound);
        }

        return batch.State == ChargeBatchState.Draft
            ? await lines.PreviewAsync(await calculator.CalculateAsync(batch.Period, batch.Lines, toIssue: false, cancellationToken), cancellationToken)
            : new DomainError(ChargeErrors.BatchIssued);
    }

    public async Task<Result<ChargeDetails>> IssueAsync(long id, IssueChargeRequest input, Guid key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return await DetailsAsync(
            await PostAsync(
                "charges.batch_issued",
                key,
                new { id, input },
                async token =>
                {
                    var batch = await DraftAsync(id, token);
                    return batch.IsSuccess ? await IssueAsync(batch.Value, input, token) : Result.Failure<long>(batch.Errors);
                },
                cancellationToken),
            cancellationToken);
    }

    /// <summary>Reverses an issued charge and cancels its debts, unless payments were allocated to one (AC-6).</summary>
    public async Task<Result<ChargeDetails>> ReverseAsync(long id, ReverseRecordRequest input, Guid key, CancellationToken cancellationToken) => await DetailsAsync(
        await treasury.ReverseAsync(
            db.ChargeBatches,
            "charges.batch_reversed",
            id,
            input,
            key,
            cancellationToken,
            check: batch => batch.State == ChargeBatchState.Draft ? new DomainError(ChargeErrors.BatchNotIssued) : null,
            after: CancelDebtsAsync),
        cancellationToken);

    /// <summary>Runs work that issues a charge once per key, under the building's lock.</summary>
    internal async Task<Result<long>> PostAsync(string operation, Guid key, object input, Func<CancellationToken, Task<Result<long>>> work, CancellationToken cancellationToken)
    {
        try
        {
            return await idempotency.RunAsync(
                operation,
                key,
                input,
                async token =>
                {
                    await treasury.LockLimitsAsync(token);
                    return await work(token);
                },
                cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A rule version it follows was changed at the same moment.
            return new DomainError(ErrorCodes.Conflict);
        }
    }

    /// <summary>Issues a saved draft: the shares it comes to now have to be the ones that were previewed. Call it under the
    /// building's lock.</summary>
    internal async Task<Result<long>> IssueAsync(ChargeBatch batch, IssueChargeRequest input, CancellationToken token)
    {
        if (batch.RecurringChargeId is { } recurring && await IsIssuedAsync(recurring, batch.Period, token))
        {
            return new DomainError(ChargeErrors.PeriodAlreadyIssued);
        }

        var calculation = await calculator.CalculateAsync(batch.Period, batch.Lines, toIssue: true, token);
        if (calculation.Problems.Count > 0)
        {
            return Result.Failure<long>(await ErrorsAsync(calculation, token));
        }

        if (!string.Equals(calculation.Fingerprint(), input.Fingerprint, StringComparison.Ordinal))
        {
            return new DomainError(ChargeErrors.PreviewOutdated);
        }

        var today = await treasury.TodayAsync(token);
        var dueDays = (await db.Buildings.AsNoTracking().SingleAsync(token)).ChargeDueDays;
        var due = input.DueDate ?? (input.IssueDate > today ? input.IssueDate : input.IssueDate.AddDays(dueDays));
        var debts = batch.Issue(input.IssueDate, due, today, calculation.Lines);
        if (!debts.IsSuccess)
        {
            return Result.Failure<long>(debts.Errors);
        }

        db.Obligations.AddRange(debts.Value);
        db.ChargeLineShares.AddRange(calculation.Lines.SelectMany(l => l.Allocation.Shares.Select(s => ChargeLineShare.Of(l.Line, s))));
        var posted = await treasury.PostAsync(batch, batch.Draft(calculation.Lines), null, null, token);
        if (!posted.IsSuccess)
        {
            return Result.Failure<long>(posted.Errors);
        }

        audit.Record("charges.batch_issued", nameof(ChargeBatch), batch.Id, new
        {
            batch.Name,
            batch.PeriodFrom,
            batch.PeriodTo,
            batch.IssueDate,
            batch.DueDate,
            Total = batch.Total!.Value.Rials,
            Debts = debts.Value.Count,
            RuleVersionIds = batch.Lines.Select(l => l.RuleVersionId).OfType<long>().Distinct().Order(),
            batch.RecurringChargeId,
            batch.JournalEntryId,
        });
        await db.SaveAsync(token);
        return Result.Success(batch.Id);
    }

    /// <summary>Whether the recurring charge was issued for any day of the period, and not reversed (FR-10).</summary>
    internal Task<bool> IsIssuedAsync(long recurringChargeId, DateRange period, CancellationToken cancellationToken) => db.ChargeBatches.AnyAsync(
        b => b.RecurringChargeId == recurringChargeId && b.State == ChargeBatchState.Issued && b.PeriodFrom <= period.End && b.PeriodTo >= period.Start, cancellationToken);

    /// <summary>Saves a draft under the building's lock and answers it.</summary>
    internal async Task<Result<ChargeDetails>> SaveAsync(Func<CancellationToken, Task<Result<ChargeBatch>>> work, CancellationToken cancellationToken) => await DetailsAsync(
        await db.InTransactionAsync(
            async token =>
            {
                await treasury.LockLimitsAsync(token);
                var saved = await work(token);
                if (!saved.IsSuccess)
                {
                    return Result.Failure<long>(saved.Errors);
                }

                await db.SaveAsync(token);
                return Result.Success(saved.Value.Id);
            },
            cancellationToken),
        cancellationToken);

    internal async Task<Result<ChargeDetails>> DetailsAsync(Result<long> saved, CancellationToken cancellationToken) =>
        saved.IsSuccess ? await GetAsync(saved.Value, cancellationToken) : Result.Failure<ChargeDetails>(saved.Errors);

    internal static object Audited(ChargeBatch batch) => new { batch.Name, batch.PeriodFrom, batch.PeriodTo, batch.RecurringChargeId, Lines = Audited(batch.Lines) };

    internal static IEnumerable<object> Audited(IEnumerable<ChargeLine> lines) => [.. lines.OrderBy(l => l.Position).Select(l => new
    {
        l.CategoryId,
        l.BlockId,
        Amount = l.Amount?.Rials,
        l.RuleId,
        SplitMethod = l.Settings?.SplitMethod.ToString(),
        Vacancy = l.Settings?.Vacancy.ToString(),
        l.Settings?.VacancyPercent,
        Proration = l.Settings?.Proration.ToString(),
        l.Settings?.RoundingUnit,
        l.Settings?.BufferPercent,
        l.ExpenseId,
        l.Note,
        Apartments = l.Apartments.OrderBy(a => a.ApartmentId).Select(a => new { a.ApartmentId, Amount = a.Amount?.Rials }).ToList(),
    })];

    private static Task<ChargeBatch?> FindAsync(IQueryable<ChargeBatch> batches, long id, CancellationToken token) =>
        batches.Include(b => b.Lines).ThenInclude(l => l.Apartments).SingleOrDefaultAsync(b => b.Id == id, token);

    private async Task<Result<ChargeBatch>> DraftAsync(long id, CancellationToken token) => await FindAsync(db.ChargeBatches, id, token) switch
    {
        null => new DomainError(ErrorCodes.NotFound),
        { State: ChargeBatchState.Draft } batch => batch,
        _ => new DomainError(ChargeErrors.BatchIssued),
    };

    private async Task<DomainError?> CancelDebtsAsync(ChargeBatch record, CancellationToken token)
    {
        var debts = await db.Obligations.Where(o => db.ChargeLines.Any(l => l.Id == o.ChargeLineId && l.BatchId == record.Id)).ToListAsync(token);
        var paid = debts.Where(d => d.PaidRials != 0).Select(d => d.TenureId).Distinct().ToList();
        if (paid.Count > 0)
        {
            var apartmentIds = await db.Tenures.AsNoTracking().Where(t => paid.Contains(t.Id)).Select(t => t.ApartmentId).Distinct().ToListAsync(token);
            return new DomainError(ChargeErrors.BatchHasPayments) { Apartments = await NumbersAsync(apartmentIds, token) };
        }

        (await db.ChargeBatches.SingleAsync(b => b.Id == record.Id, token)).Reverse(debts);
        return null;
    }

    /// <summary>What is wrong with each line, naming the apartments (FR-13).</summary>
    private async Task<IReadOnlyList<DomainError>> ErrorsAsync(ChargeCalculation calculation, CancellationToken token)
    {
        var errors = new List<DomainError>();
        foreach (var problem in calculation.Problems.GroupBy(p => (p.Line, p.Problem.Code)))
        {
            var apartments = await NumbersAsync([.. problem.Select(p => p.Problem.ApartmentId).OfType<long>().Distinct()], token);
            errors.Add(new DomainError(problem.Key.Code, problem.Key.Line is { } line ? $"lines[{line}]" : "lines") { Apartments = apartments.Count > 0 ? apartments : null });
        }

        return errors;
    }

    private async Task<IReadOnlyList<string>> NumbersAsync(List<long> apartmentIds, CancellationToken token)
    {
        if (apartmentIds.Count == 0)
        {
            return [];
        }

        var numbers = await lines.ApartmentsAsync(token);
        return [.. apartmentIds.Where(numbers.ContainsKey).Select(id => numbers[id]).Order(StringComparer.Ordinal)];
    }

    private async Task<IReadOnlyList<ChargeItem>> DescribeAsync(IReadOnlyList<ChargeBatch> batches, CancellationToken cancellationToken)
    {
        var blocks = await ShownBlocks.ListAsync(db, cancellationToken);
        return [.. batches.Select(b => new ChargeItem(
            b.Id,
            b.Name,
            b.PeriodFrom,
            b.PeriodTo,
            (Contracts.Charges.ChargeBatchState)(int)b.State,
            b.Lines.Any(l => l.BlockId is null),
            [.. blocks.Where(block => b.Lines.Any(l => l.BlockId == block.Id))],
            b.IssueDate,
            b.DueDate,
            b.Total?.Rials,
            b.RecurringChargeId))];
    }

    private async Task<IssuedCharge?> IssuedAsync(ChargeBatch batch, CancellationToken cancellationToken)
    {
        if (batch.JournalEntryId is not { } entryId)
        {
            return null;
        }

        var postedBy = await db.JournalEntries.AsNoTracking().Where(e => e.Id == entryId).Select(e => e.PostedByUserId).SingleAsync(cancellationToken);
        var (totals, shares) = await lines.IssuedAsync(batch, cancellationToken);
        return new IssuedCharge(
            entryId,
            postedBy is { } userId ? (await users.FindAsync(userId, cancellationToken))?.DisplayName : null,
            totals,
            shares,
            (await treasury.ReversalsAsync([entryId], cancellationToken)).GetValueOrDefault(entryId));
    }
}
