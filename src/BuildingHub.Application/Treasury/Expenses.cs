using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Buildings;
using BuildingHub.Application.Common;
using BuildingHub.Application.Files;
using BuildingHub.Application.People;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Domain.Charges;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Treasury;
using Microsoft.EntityFrameworkCore;
using PaidFrom = BuildingHub.Domain.Treasury.PaidFrom;

namespace BuildingHub.Application.Treasury;

/// <summary>The filters of the expense list. <c>ProviderId</c> gives the payment history of one provider (R-0027
/// FR-8).</summary>
public sealed record ExpenseFilter(
    DateOnly? From = null,
    DateOnly? To = null,
    long? CategoryId = null,
    Contracts.Ledger.FundCode? Fund = null,
    long? BlockId = null,
    bool WholeBuilding = false,
    bool WithoutAttachment = false,
    bool PaidByManager = false,
    long? ProviderId = null);

/// <summary>What the building spends (R-0012 FR-1, FR-2, FR-5; R-0027 FR-5, FR-6, FR-8). An expense is posted with the record;
/// a wrong one is reversed and recorded again.</summary>
public sealed class Expenses(
    IAppDb db,
    TreasuryPosting treasury,
    MoneyOverviews money,
    PaymentDetails payments,
    StoredFiles files,
    IUserAccounts users,
    IRequestContext request,
    Idempotency idempotency,
    AuditLog audit)
{
    /// <summary>Expenses, the latest recorded first, or sorted by <c>date</c> or <c>amount</c>.</summary>
    public async Task<Result<ExpenseList>> ListAsync(ExpenseFilter filter, string? sort, string? dir, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var parsed = ListQuery.Parse(sort, dir, page, pageSize, "date", "amount");
        if (!parsed.IsSuccess)
        {
            return Result.Failure<ExpenseList>(parsed.Errors);
        }

        var query = parsed.Value;
        var expenses = Filter(filter);
        var total = await expenses.CountAsync(cancellationToken);

        // Every line that debits belongs to the expense account, so the debits of the entry are its amount.
        var amount = await db.JournalLines.AsNoTracking()
            .Where(l => expenses.Any(e => e.JournalEntryId == l.JournalEntryId) && !db.JournalEntries.Any(r => r.ReversesEntryId == l.JournalEntryId))
            .SumAsync(l => l.DebitRials, cancellationToken);
        var sorted = (query.Sort, query.Descending) switch
        {
            ("date", true) => expenses.OrderByDescending(e => e.Date).ThenByDescending(e => e.Id),
            ("date", false) => expenses.OrderBy(e => e.Date).ThenBy(e => e.Id),
            ("amount", true) => expenses.OrderByDescending(e => e.Amount).ThenByDescending(e => e.Id),
            ("amount", false) => expenses.OrderBy(e => e.Amount).ThenBy(e => e.Id),
            (_, true) => expenses.OrderByDescending(e => e.Id),
            (_, false) => expenses.OrderBy(e => e.Id),
        };
        var rows = await sorted.Skip(query.Skip).Take(query.PageSize).ToListAsync(cancellationToken);
        return new ExpenseList(await DescribeAsync(rows, cancellationToken), query.Page, query.PageSize, total, amount);
    }

    public async Task<Result<ExpenseDetails>> GetAsync(long id, CancellationToken cancellationToken)
    {
        if (await db.Expenses.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, cancellationToken) is not { } expense)
        {
            return new DomainError(ErrorCodes.NotFound);
        }

        var item = (await DescribeAsync([expense], cancellationToken))[0];
        var fileIds = await db.ExpenseFiles.AsNoTracking().Where(f => f.ExpenseId == id).OrderBy(f => f.FileId).Select(f => f.FileId).ToListAsync(cancellationToken);
        var items = await files.ItemsAsync(fileIds.Select(f => (long?)f), cancellationToken);
        string? paidBy = null;
        if (expense.PaidFrom == PaidFrom.Manager)
        {
            var userId = await db.JournalLines.AsNoTracking().Where(l => l.JournalEntryId == expense.JournalEntryId && l.ManagementTermId != null)
                .Join(db.ManagementTerms, l => l.ManagementTermId, t => t.Id, (_, t) => t.UserId).SingleAsync(cancellationToken);
            paidBy = (await users.FindAsync(userId, cancellationToken))?.DisplayName;
        }

        var reversals = await treasury.ReversalsAsync([expense.JournalEntryId], cancellationToken);
        return new ExpenseDetails(item, paidBy, [.. fileIds.Select(f => items[f])], reversals.Values.SingleOrDefault());
    }

    /// <summary>Records and posts an expense. Too little money, or no attachment, gives a warning and no refusal.</summary>
    public async Task<Result<RecordExpenseResponse>> RecordAsync(RecordExpenseRequest input, Guid key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var recorded = await idempotency.RunAsync("treasury.expense_recorded", key, input, token => RecordAsync(input, token), cancellationToken);
        if (!recorded.IsSuccess)
        {
            return Result.Failure<RecordExpenseResponse>(recorded.Errors);
        }

        var details = (await GetAsync(recorded.Value, cancellationToken)).Value;
        return new RecordExpenseResponse(details, await WarningsAsync(details.Expense, cancellationToken));
    }

    /// <summary>Adds the manager's uploads to an expense, for example the invoice that came later.</summary>
    public async Task<Result<ExpenseDetails>> AddFilesAsync(long id, AddRecordFilesRequest input, CancellationToken cancellationToken)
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
                    if (!await db.Expenses.AnyAsync(e => e.Id == id, token))
                    {
                        return new DomainError(ErrorCodes.NotFound);
                    }

                    var linked = await LinkAsync(id, input.FileIds, await db.ExpenseFiles.CountAsync(f => f.ExpenseId == id, token), token);
                    if (!linked.IsSuccess)
                    {
                        return Result.Failure<long>(linked.Errors);
                    }

                    audit.Record("treasury.expense_files_added", nameof(Expense), id, new { FileIds = linked.Value });
                    await db.SaveAsync(token);
                    return Result.Success(id);
                },
                cancellationToken);
            return added.IsSuccess ? await GetAsync(id, cancellationToken) : Result.Failure<ExpenseDetails>(added.Errors);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new DomainError(ErrorCodes.Conflict);
        }
    }

    /// <summary>Takes an expense back. One the manager paid and was paid back for waits until the reimbursement is reversed;
    /// otherwise the manager would owe the building.</summary>
    public async Task<Result<ExpenseDetails>> ReverseAsync(long id, ReverseRecordRequest input, Guid key, CancellationToken cancellationToken)
    {
        var reversed = await treasury.ReverseAsync(
            db.Expenses,
            "treasury.expense_reversed",
            id,
            input,
            key,
            cancellationToken,
            after: async (expense, token) =>
            {
                if (expense.PaidFrom != PaidFrom.Manager)
                {
                    return null;
                }

                var term = await db.JournalLines.AsNoTracking().Where(l => l.JournalEntryId == expense.JournalEntryId && l.ManagementTermId != null)
                    .Select(l => l.ManagementTermId).SingleAsync(token);
                var owed = await treasury.BalancesAsync(ChartOfAccounts.PayableToManager, term, token);
                return owed.GetValueOrDefault(expense.Fund) > 0 ? new DomainError(TreasuryErrors.ExpenseReimbursed) : null;
            });
        return reversed.IsSuccess ? await GetAsync(id, cancellationToken) : Result.Failure<ExpenseDetails>(reversed.Errors);
    }

    private async Task<Result<long>> RecordAsync(RecordExpenseRequest input, CancellationToken token)
    {
        var created = Expense.Create(
            input.Date,
            await treasury.TodayAsync(token),
            input.CategoryId,
            (FundCode)(int)input.Fund,
            input.BlockId,
            input.Amount,
            input.Description,
            (PaidFrom)(int)input.PaidFrom,
            input.ProviderId,
            input.PayeeName);
        var errors = new List<DomainError>(created.Errors);
        var category = await db.CostCategories.AsNoTracking().SingleOrDefaultAsync(c => c.Id == input.CategoryId, token);
        if (category is null)
        {
            errors.Add(new DomainError(PeopleErrors.UnknownReference, "categoryId"));
        }
        else if (!category.IsActive || category.ExpenseAccountId is null)
        {
            errors.Add(new DomainError(ChargeErrors.CategoryNotOffered, "categoryId"));
        }

        if (await treasury.CheckBlockAsync(input.BlockId, token) is { } unknownBlock)
        {
            errors.Add(unknownBlock);
        }

        var detail = await PaidToAsync(input, errors, token);
        if (errors.Count > 0)
        {
            return Result.Failure<long>(errors);
        }

        var userId = request.UserId;
        var term = await db.ManagementTerms.AsNoTracking().Where(t => t.EndedAt == null && t.UserId == userId).Select(t => t.Id).SingleAsync(token);
        var expense = created.Value;
        if (expense.PaidFrom == PaidFrom.Manager && !await db.PaymentDetails.AnyAsync(d => d.ManagementTermId == term, token))
        {
            return new DomainError(TreasuryErrors.ManagerPaymentDetailsRequired);
        }

        if (detail is not null)
        {
            var paidTo = PaidTo.CopyOf(detail);
            db.PaidTo.Add(paidTo);
            await db.SaveAsync(token);
            expense.PaidTo(paidTo.Id);
        }

        db.Expenses.Add(expense);
        var account = await db.Accounts.AsNoTracking().Where(a => a.Id == category!.ExpenseAccountId).Select(a => a.Code).SingleAsync(token);
        var posted = await treasury.PostAsync(expense, expense.Draft(account, term), "paidFrom", "categoryId", token);
        if (!posted.IsSuccess)
        {
            return Result.Failure<long>(posted.Errors);
        }

        var linked = await LinkAsync(expense.Id, input.FileIds, 0, token);
        if (!linked.IsSuccess)
        {
            return Result.Failure<long>(linked.Errors);
        }

        audit.Record("treasury.expense_recorded", nameof(Expense), expense.Id, new
        {
            expense.Date,
            expense.CategoryId,
            Fund = expense.Fund.ToString(),
            Amount = expense.Amount.Rials,
            PaidFrom = expense.PaidFrom.ToString(),
            expense.BlockId,
            expense.ProviderId,
            PaidTo = detail is null ? null : new { Kind = detail.Kind.ToString(), detail.Last4 },
            expense.JournalEntryId,
            FileIds = linked.Value,
        });
        await db.SaveAsync(token);
        return Result.Success(expense.Id);
    }

    /// <summary>The provider's detail the money went to (R-0027 FR-5): the one named, or their default unless the expense was
    /// paid in cash.</summary>
    private async Task<PaymentDetail?> PaidToAsync(RecordExpenseRequest input, List<DomainError> errors, CancellationToken token)
    {
        var inCash = input.PaidFrom == Contracts.Treasury.PaidFrom.CashBox;
        if (input.PaymentDetailId is not null && (inCash || input.ProviderId is null))
        {
            errors.Add(new DomainError(PeopleErrors.NotApplicable, "paymentDetailId"));
            return null;
        }

        if (input.ProviderId is not { } providerId)
        {
            return null;
        }

        if (!await db.PartyServiceCategories.AnyAsync(c => c.PartyId == providerId, token))
        {
            errors.Add(new DomainError(PeopleErrors.UnknownReference, "providerId"));
            return null;
        }

        if (inCash)
        {
            return null;
        }

        var details = db.PaymentDetails.AsNoTracking().Where(d => d.PartyId == providerId);
        if (input.PaymentDetailId is not { } detailId)
        {
            return await details.SingleOrDefaultAsync(d => d.IsDefault, token);
        }

        var detail = await details.SingleOrDefaultAsync(d => d.Id == detailId, token);
        if (detail is null)
        {
            errors.Add(new DomainError(PeopleErrors.UnknownReference, "paymentDetailId"));
        }

        return detail;
    }

    private async Task<Result<IReadOnlyList<long>>> LinkAsync(long expenseId, IReadOnlyList<long>? fileIds, int existing, CancellationToken token)
    {
        var linked = await files.LinkAsync(fileIds, "fileIds", ExpenseFile.MaxPerExpense - existing, imagesOnly: false, token);
        if (!linked.IsSuccess)
        {
            return Result.Failure<IReadOnlyList<long>>(linked.Errors);
        }

        db.ExpenseFiles.AddRange(linked.Value.Select(f => ExpenseFile.Of(expenseId, f.Id)));
        return Result.Success<IReadOnlyList<long>>([.. linked.Value.Select(f => f.Id)]);
    }

    private async Task<IReadOnlyList<ExpenseWarning>> WarningsAsync(ExpenseItem expense, CancellationToken cancellationToken)
    {
        var warnings = new List<ExpenseWarning>();
        if (expense.FileCount == 0 && (await db.Buildings.AsNoTracking().SingleAsync(cancellationToken)).WarnMissingAttachments)
        {
            warnings.Add(new ExpenseWarning(ExpenseWarningKind.NoAttachment, null));
        }

        if (expense.Block is { } block
            && (await money.BlocksAsync(cancellationToken)).FirstOrDefault(b => b.Block.Id == block.Id && b.Fund == expense.Fund) is { Left: < 0 } left)
        {
            warnings.Add(new ExpenseWarning(ExpenseWarningKind.BlockShort, -left.Left));
        }

        var fund = (await money.FundsAsync(cancellationToken)).Single(f => f.Fund == expense.Fund);
        var rest = fund.Bank + fund.Cash - fund.OwedToManagers;
        if (rest < 0)
        {
            warnings.Add(new ExpenseWarning(ExpenseWarningKind.FundShort, -rest));
        }

        return warnings;
    }

    private IQueryable<Expense> Filter(ExpenseFilter filter)
    {
        var expenses = db.Expenses.AsNoTracking();
        if (filter.From is { } from)
        {
            expenses = expenses.Where(e => e.Date >= from);
        }

        if (filter.To is { } to)
        {
            expenses = expenses.Where(e => e.Date <= to);
        }

        if (filter.CategoryId is { } category)
        {
            expenses = expenses.Where(e => e.CategoryId == category);
        }

        if (filter.Fund is { } wanted)
        {
            var fund = (FundCode)(int)wanted;
            expenses = expenses.Where(e => e.Fund == fund);
        }

        if (filter.BlockId is { } block)
        {
            expenses = expenses.Where(e => e.BlockId == block);
        }

        if (filter.WholeBuilding)
        {
            expenses = expenses.Where(e => e.BlockId == null);
        }

        if (filter.WithoutAttachment)
        {
            expenses = expenses.Where(e => !db.ExpenseFiles.Any(f => f.ExpenseId == e.Id));
        }

        if (filter.PaidByManager)
        {
            expenses = expenses.Where(e => e.PaidFrom == PaidFrom.Manager);
        }

        if (filter.ProviderId is { } provider)
        {
            expenses = expenses.Where(e => e.ProviderId == provider);
        }

        return expenses;
    }

    private async Task<IReadOnlyList<ExpenseItem>> DescribeAsync(List<Expense> expenses, CancellationToken cancellationToken)
    {
        var categoryIds = expenses.Select(e => e.CategoryId).Distinct().ToList();
        var categories = await db.CostCategories.AsNoTracking().Where(c => categoryIds.Contains(c.Id))
            .Join(db.Accounts, c => c.ExpenseAccountId, a => a.Id, (c, a) => new { c.Id, c.NameFa, c.NameEn, a.Type })
            .ToDictionaryAsync(c => c.Id, cancellationToken);
        var providerIds = expenses.Select(e => e.ProviderId).OfType<long>().Distinct().ToList();
        var providers = await db.Parties.AsNoTracking().Where(p => providerIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.DisplayName, cancellationToken);
        var paidToIds = expenses.Select(e => e.PaidToId).OfType<long>().ToList();
        var paidTo = await db.PaidTo.AsNoTracking().Where(p => paidToIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, cancellationToken);
        var ids = expenses.Select(e => e.Id).ToList();
        var fileCounts = await db.ExpenseFiles.AsNoTracking().Where(f => ids.Contains(f.ExpenseId)).GroupBy(f => f.ExpenseId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
        var blocks = await ShownBlocks.ByIdAsync(db, cancellationToken);
        var reversals = await treasury.ReversalsAsync(expenses.Select(e => e.JournalEntryId), cancellationToken);
        return [.. expenses.Select(e =>
        {
            var category = categories[e.CategoryId];
            return new ExpenseItem(
                e.Id,
                e.Date,
                new CostCategoryReference(category.Id, category.NameFa, category.NameEn),
                (Contracts.Ledger.AccountType)(int)category.Type,
                (Contracts.Ledger.FundCode)(int)e.Fund,
                blocks.Find(e.BlockId),
                e.Amount.Rials,
                e.Description,
                (Contracts.Treasury.PaidFrom)(int)e.PaidFrom,
                e.ProviderId,
                e.ProviderId is { } provider ? providers[provider] : e.PayeeName!,
                e.PaidToId is { } copy ? payments.DescribePaidTo(paidTo[copy]) : null,
                fileCounts.GetValueOrDefault(e.Id),
                e.JournalEntryId!.Value,
                reversals.ContainsKey(e.JournalEntryId.Value));
        })];
    }
}
