using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Application.Ledger;
using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Errors;
using BuildingHub.Domain.Charges;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;
using PayerRole = BuildingHub.Domain.Charges.PayerRole;
using VacancyTreatment = BuildingHub.Domain.Rules.VacancyTreatment;

namespace BuildingHub.Application.Charges;

/// <summary>The building's cost categories (R-0008 FR-2, FR-4; R-0012 FR-1). A category that records use keeps its payer, fund
/// and accounts, so the past stays readable; it is deactivated, never deleted.</summary>
public sealed class CostCategories(IAppDb db, AuditLog audit, ILedgerLocks locks)
{
    public const string NameFaIndex = "IX_CostCategory_NameFa";
    public const string NameEnIndex = "IX_CostCategory_NameEn";

    /// <summary>Every category in the order they were added, inactive ones included.</summary>
    public async Task<IReadOnlyList<CostCategoryItem>> ListAsync(CancellationToken cancellationToken)
    {
        var accounts = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Id, cancellationToken);
        var used = await UsedIds().Distinct().ToListAsync(cancellationToken);
        return [.. (await db.CostCategories.AsNoTracking().OrderBy(c => c.Id).ToListAsync(cancellationToken)).Select(c => new CostCategoryItem(
            c.Id,
            c.NameFa,
            c.NameEn,
            (Contracts.Charges.PayerRole)(int)c.Payer,
            (Contracts.Ledger.FundCode)(int)c.Fund,
            c.IncomeAccountId is { } income ? Reference(accounts[income]) : null,
            c.ExpenseAccountId is { } expense ? Reference(accounts[expense]) : null,
            (Contracts.Rules.VacancyTreatment)(int)c.Vacancy,
            c.VacancyPercent,
            c.IsActive,
            used.Contains(c.Id)))];
    }

    public Task<Result<IReadOnlyList<CostCategoryItem>>> AddAsync(SaveCostCategoryRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return SaveAsync(
            async token =>
            {
                var wanted = ToDomain(input);
                var created = CostCategory.Create(wanted);
                var errors = created.Errors.Concat(await CheckAccountsAsync(wanted, null, token)).ToList();
                if (errors.Count > 0)
                {
                    return errors;
                }

                db.CostCategories.Add(created.Value);
                await db.SaveAsync(token);
                audit.Record("charges.category_added", nameof(CostCategory), created.Value.Id, Audited(created.Value));
                return [];
            },
            cancellationToken);
    }

    public Task<Result<IReadOnlyList<CostCategoryItem>>> UpdateAsync(long id, SaveCostCategoryRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return ChangeAsync(
            id,
            async (category, token) =>
            {
                // A charge being issued finishes first, and then uses the category.
                await locks.LockFiscalYearsAsync(token);
                var wanted = ToDomain(input);
                if (category.ChangesPosting(wanted) && await UsedIds().ContainsAsync(id, token))
                {
                    return [new DomainError(ChargeErrors.CategoryInUse)];
                }

                var errors = (await CheckAccountsAsync(wanted, category, token)).ToList();
                return errors.Count > 0 ? errors : category.Change(wanted);
            },
            "charges.category_changed",
            cancellationToken);
    }

    /// <summary>Offers a category for new records, or no longer.</summary>
    public Task<Result<IReadOnlyList<CostCategoryItem>>> SetActiveAsync(long id, bool isActive, CancellationToken cancellationToken) => ChangeAsync(
        id,
        (category, _) =>
        {
            category.SetActive(isActive);
            return Task.FromResult<IReadOnlyList<DomainError>>([]);
        },
        isActive ? "charges.category_activated" : "charges.category_deactivated",
        cancellationToken);

    internal static AccountReference Reference(Account account) =>
        new(account.Id, account.Code, account.NameFa, account.NameEn, (Contracts.Ledger.AccountType)(int)account.Type);

    /// <summary>The categories of expenses and of issued charges. Drafts and recurring charges take a category as it is when
    /// they are issued.</summary>
    private IQueryable<long> UsedIds() => db.Expenses.AsNoTracking().Select(e => e.CategoryId)
        .Union(db.ChargeLines.AsNoTracking().Where(l => db.ChargeBatches.Any(b => b.Id == l.BatchId && b.JournalEntryId != null)).Select(l => l.CategoryId));

    private Task<Result<IReadOnlyList<CostCategoryItem>>> ChangeAsync(
        long id, Func<CostCategory, CancellationToken, Task<IReadOnlyList<DomainError>>> change, string action, CancellationToken cancellationToken) => SaveAsync(
        async token =>
        {
            if (await db.CostCategories.SingleOrDefaultAsync(c => c.Id == id, token) is not { } category)
            {
                return [new DomainError(ErrorCodes.NotFound)];
            }

            var before = Audited(category);
            var errors = await change(category, token);
            if (errors.Count == 0)
            {
                audit.Record(action, nameof(CostCategory), id, new { Before = before, After = Audited(category) });
            }

            return errors;
        },
        cancellationToken);

    private async Task<Result<IReadOnlyList<CostCategoryItem>>> SaveAsync(Func<CancellationToken, Task<IReadOnlyList<DomainError>>> work, CancellationToken cancellationToken)
    {
        try
        {
            return await db.InTransactionAsync(
                async token =>
                {
                    var errors = await work(token);
                    if (errors.Count > 0)
                    {
                        return Result.Failure<IReadOnlyList<CostCategoryItem>>(errors);
                    }

                    await db.SaveAsync(token);
                    return Result.Success(await ListAsync(token));
                },
                cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new DomainError(ErrorCodes.Conflict);
        }
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, NameFaIndex))
        {
            return new DomainError(ChargeErrors.CategoryNameTaken, "nameFa");
        }
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, NameEnIndex))
        {
            return new DomainError(ChargeErrors.CategoryNameTaken, "nameEn");
        }
    }

    /// <summary>The income account must be an income account that charges may use, the expense account one of the expense
    /// groups. An inactive one is refused unless the category has it already.</summary>
    private async Task<IEnumerable<DomainError>> CheckAccountsAsync(CostCategoryInput input, CostCategory? current, CancellationToken token)
    {
        var ids = new[] { input.IncomeAccountId, input.ExpenseAccountId }.OfType<long>().ToList();
        var accounts = await db.Accounts.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, token);
        return new[]
        {
            Check(input.IncomeAccountId, current?.IncomeAccountId, "incomeAccountId", a => a.Type == AccountType.Income && a.Code is not (ChartOfAccounts.BufferContributions or ChartOfAccounts.RoundingDifferences)),
            Check(input.ExpenseAccountId, current?.ExpenseAccountId, "expenseAccountId", a => Account.IsYearly(a.Type) && a.Type != AccountType.Income && a.Code != "6900"),
        }.OfType<DomainError>();

        DomainError? Check(long? id, long? had, string field, Func<Account, bool> allowed) => id switch
        {
            null => null,
            { } known when !accounts.TryGetValue(known, out var account) => new DomainError(PeopleErrors.UnknownReference, field),
            { } known when !allowed(accounts[known]) => new DomainError(LedgerErrors.AccountNotAllowed, field),
            { } known when !accounts[known].IsActive && known != had => new DomainError(LedgerErrors.AccountInactive, field),
            _ => null,
        };
    }

    private static CostCategoryInput ToDomain(SaveCostCategoryRequest input) => new(
        input.NameFa,
        input.NameEn,
        (PayerRole)(int)input.Payer,
        (FundCode)(int)input.Fund,
        input.IncomeAccountId,
        input.ExpenseAccountId,
        (VacancyTreatment)(int)input.Vacancy,
        input.VacancyPercent);

    private static object Audited(CostCategory c) => new
    {
        c.NameFa,
        c.NameEn,
        Payer = c.Payer.ToString(),
        Fund = c.Fund.ToString(),
        c.IncomeAccountId,
        c.ExpenseAccountId,
        Vacancy = c.Vacancy.ToString(),
        c.VacancyPercent,
        c.IsActive,
    };
}
