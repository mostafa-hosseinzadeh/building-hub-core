using BuildingHub.Application.Audit;
using BuildingHub.Application.Buildings;
using BuildingHub.Application.Common;
using BuildingHub.Application.Files;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Treasury;
using Microsoft.EntityFrameworkCore;
using MoneyAccountKind = BuildingHub.Domain.Treasury.MoneyAccountKind;

namespace BuildingHub.Application.Treasury;

/// <summary>Income other than charges (R-0012 FR-3), such as rent of the roof and bank interest.</summary>
public sealed class OtherIncomes(IAppDb db, TreasuryPosting treasury, StoredFiles files, Idempotency idempotency, AuditLog audit)
{
    /// <summary>Other income, the latest recorded first, or sorted by <c>date</c> or <c>amount</c>.</summary>
    public async Task<Result<PagedList<OtherIncomeItem>>> ListAsync(
        long? fiscalYearId, long? blockId, bool wholeBuilding, string? sort, string? dir, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var parsed = ListQuery.Parse(sort, dir, page, pageSize, "date", "amount");
        if (!parsed.IsSuccess)
        {
            return Result.Failure<PagedList<OtherIncomeItem>>(parsed.Errors);
        }

        var query = parsed.Value;
        var incomes = db.OtherIncomes.AsNoTracking()
            .Where(i => (fiscalYearId == null || db.FiscalYears.Any(y => y.Id == fiscalYearId && y.StartDate <= i.Date && i.Date <= y.EndDate))
                && (blockId == null || i.BlockId == blockId)
                && (!wholeBuilding || i.BlockId == null));
        var sorted = (query.Sort, query.Descending) switch
        {
            ("date", true) => incomes.OrderByDescending(i => i.Date).ThenByDescending(i => i.Id),
            ("date", false) => incomes.OrderBy(i => i.Date).ThenBy(i => i.Id),
            ("amount", true) => incomes.OrderByDescending(i => i.Amount).ThenByDescending(i => i.Id),
            ("amount", false) => incomes.OrderBy(i => i.Amount).ThenBy(i => i.Id),
            (_, true) => incomes.OrderByDescending(i => i.Id),
            (_, false) => incomes.OrderBy(i => i.Id),
        };
        var total = await incomes.CountAsync(cancellationToken);
        var rows = await sorted.Skip(query.Skip).Take(query.PageSize).ToListAsync(cancellationToken);
        return new PagedList<OtherIncomeItem>(await DescribeAsync(rows, cancellationToken), query.Page, query.PageSize, total);
    }

    public async Task<Result<OtherIncomeItem>> GetAsync(long id, CancellationToken cancellationToken) =>
        await db.OtherIncomes.AsNoTracking().SingleOrDefaultAsync(i => i.Id == id, cancellationToken) is { } income
            ? (await DescribeAsync([income], cancellationToken))[0]
            : new DomainError(ErrorCodes.NotFound);

    public async Task<Result<OtherIncomeItem>> RecordAsync(RecordOtherIncomeRequest input, Guid key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var recorded = await idempotency.RunAsync("treasury.other_income_recorded", key, input, token => RecordAsync(input, token), cancellationToken);
        return recorded.IsSuccess ? await GetAsync(recorded.Value, cancellationToken) : Result.Failure<OtherIncomeItem>(recorded.Errors);
    }

    /// <summary>Adds the manager's uploads to an income.</summary>
    public async Task<Result<OtherIncomeItem>> AddFilesAsync(long id, AddRecordFilesRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.FileIds is not { Count: > 0 })
        {
            return new DomainError(TextRules.Required, "fileIds");
        }

        try
        {
            var added = await db.InTransactionAsync(
                async token =>
                {
                    if (!await db.OtherIncomes.AnyAsync(i => i.Id == id, token))
                    {
                        return new DomainError(ErrorCodes.NotFound);
                    }

                    var linked = await LinkAsync(id, input.FileIds, await db.OtherIncomeFiles.CountAsync(f => f.OtherIncomeId == id, token), token);
                    if (!linked.IsSuccess)
                    {
                        return Result.Failure<long>(linked.Errors);
                    }

                    audit.Record("treasury.other_income_files_added", nameof(OtherIncome), id, new { FileIds = linked.Value });
                    await db.SaveAsync(token);
                    return Result.Success(id);
                },
                cancellationToken);
            return added.IsSuccess ? await GetAsync(id, cancellationToken) : Result.Failure<OtherIncomeItem>(added.Errors);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new DomainError(ErrorCodes.Conflict);
        }
    }

    public async Task<Result<OtherIncomeItem>> ReverseAsync(long id, ReverseRecordRequest input, Guid key, CancellationToken cancellationToken)
    {
        var reversed = await treasury.ReverseAsync(db.OtherIncomes, "treasury.other_income_reversed", id, input, key, cancellationToken);
        return reversed.IsSuccess ? await GetAsync(id, cancellationToken) : Result.Failure<OtherIncomeItem>(reversed.Errors);
    }

    private async Task<Result<long>> RecordAsync(RecordOtherIncomeRequest input, CancellationToken token)
    {
        var created = OtherIncome.Create(
            input.Date,
            await treasury.TodayAsync(token),
            input.AccountId,
            (FundCode)(int)input.Fund,
            input.BlockId,
            input.Amount,
            input.Description,
            (MoneyAccountKind)(int)input.ReceivedIn);
        var errors = new List<DomainError>(created.Errors);
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == input.AccountId, token);
        if (account is null)
        {
            errors.Add(new DomainError(PeopleErrors.UnknownReference, "accountId"));
        }
        else if (account.Type != AccountType.Income || account.IsSystem)
        {
            // Charges, payments and rounding keep their own income accounts equal to their records.
            errors.Add(new DomainError(LedgerErrors.AccountNotAllowed, "accountId"));
        }

        if (await treasury.CheckBlockAsync(input.BlockId, token) is { } unknownBlock)
        {
            errors.Add(unknownBlock);
        }

        if (errors.Count > 0)
        {
            return Result.Failure<long>(errors);
        }

        var income = created.Value;
        db.OtherIncomes.Add(income);
        var posted = await treasury.PostAsync(income, income.Draft(account!.Code), "receivedIn", "accountId", token);
        if (!posted.IsSuccess)
        {
            return Result.Failure<long>(posted.Errors);
        }

        var linked = await LinkAsync(income.Id, input.FileIds, 0, token);
        if (!linked.IsSuccess)
        {
            return Result.Failure<long>(linked.Errors);
        }

        audit.Record("treasury.other_income_recorded", nameof(OtherIncome), income.Id, new
        {
            income.Date,
            Account = account.Code,
            Fund = income.Fund.ToString(),
            Amount = income.Amount.Rials,
            ReceivedIn = income.ReceivedIn.ToString(),
            income.BlockId,
            income.JournalEntryId,
            FileIds = linked.Value,
        });
        await db.SaveAsync(token);
        return Result.Success(income.Id);
    }

    private async Task<Result<IReadOnlyList<long>>> LinkAsync(long incomeId, IReadOnlyList<long>? fileIds, int existing, CancellationToken token)
    {
        var linked = await files.LinkAsync(fileIds, "fileIds", OtherIncomeFile.MaxPerIncome - existing, imagesOnly: false, token);
        if (!linked.IsSuccess)
        {
            return Result.Failure<IReadOnlyList<long>>(linked.Errors);
        }

        db.OtherIncomeFiles.AddRange(linked.Value.Select(f => OtherIncomeFile.Of(incomeId, f.Id)));
        return Result.Success<IReadOnlyList<long>>([.. linked.Value.Select(f => f.Id)]);
    }

    private async Task<IReadOnlyList<OtherIncomeItem>> DescribeAsync(List<OtherIncome> incomes, CancellationToken cancellationToken)
    {
        var ids = incomes.Select(i => i.Id).ToList();
        var accountIds = incomes.Select(i => i.AccountId).Distinct().ToList();
        var accounts = await db.Accounts.AsNoTracking().Where(a => accountIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, cancellationToken);
        var linked = await db.OtherIncomeFiles.AsNoTracking().Where(f => ids.Contains(f.OtherIncomeId)).OrderBy(f => f.FileId).ToListAsync(cancellationToken);
        var items = await files.ItemsAsync(linked.Select(f => (long?)f.FileId), cancellationToken);
        var byIncome = linked.ToLookup(f => f.OtherIncomeId, f => items[f.FileId]);
        var blocks = await ShownBlocks.ByIdAsync(db, cancellationToken);
        var reversals = await treasury.ReversalsAsync(incomes.Select(i => i.JournalEntryId), cancellationToken);
        return [.. incomes.Select(i => new OtherIncomeItem(
            i.Id,
            i.Date,
            Charges.CostCategories.Reference(accounts[i.AccountId]),
            (Contracts.Ledger.FundCode)(int)i.Fund,
            blocks.Find(i.BlockId),
            i.Amount.Rials,
            i.Description,
            (Contracts.Treasury.MoneyAccountKind)(int)i.ReceivedIn,
            [.. byIncome[i.Id]],
            i.JournalEntryId!.Value,
            reversals.GetValueOrDefault(i.JournalEntryId.Value)))];
    }
}
