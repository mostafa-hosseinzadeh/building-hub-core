using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using Microsoft.EntityFrameworkCore;
using AccountType = BuildingHub.Domain.Ledger.AccountType;
using JournalEntryKind = BuildingHub.Domain.Ledger.JournalEntryKind;

namespace BuildingHub.Application.Ledger;

/// <summary>The building's chart of accounts (R-0007 FR-1): the list with balances, and the manager's changes. An
/// account is never deleted, and its code and type never change.</summary>
public sealed class LedgerAccounts(IAppDb db, DataScopes scopes, ILedgerLocks locks, AuditLog audit, TimeProvider clock)
{
    private const string CodeIndex = "IX_Account_Code";

    /// <summary>The chart with balances of a fiscal year, the current one when <paramref name="fiscalYearId"/> is null.
    /// The year's closing entries are left out, so the income and expenses of a closed year still show.</summary>
    public async Task<Result<AccountsResponse>> ListAsync(long? fiscalYearId, CancellationToken cancellationToken)
    {
        var building = await db.Buildings.AsNoTracking().SingleAsync(cancellationToken);
        var today = building.DateOf(clock.GetUtcNow());
        var years = await db.FiscalYears.AsNoTracking().OrderBy(y => y.StartDate).ToListAsync(cancellationToken);
        var year = fiscalYearId is { } id
            ? years.Find(y => y.Id == id)
            : years.Find(y => y.StartDate <= today && today <= y.EndDate) ?? (today < years[0].StartDate ? years[0] : null);
        if (year is null && fiscalYearId is not null)
        {
            return new DomainError(ErrorCodes.NotFound);
        }

        var period = year is not null
            ? new DateRange(year.StartDate, year.EndDate)
            : FiscalYears.NotOpened(years[^1].EndDate, building, today).First(p => p.Start <= today && today <= p.End);
        var asOf = today < period.Start || today > period.End ? period.End : today;
        var accounts = await db.Accounts.AsNoTracking().OrderBy(a => a.Code).ToListAsync(cancellationToken);
        var balances = (await scopes.GetAsync(cancellationToken)).All ? await BalancesAsync(year?.Id, period.Start, asOf, cancellationToken) : null;
        return new AccountsResponse(period.Start, period.End, asOf, [.. accounts.Select(a => ToItem(a, balances))]);
    }

    public async Task<Result<AccountItem>> AddAsync(AddAccountRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var check = Create();
        if (!check.IsSuccess)
        {
            return Result.Failure<AccountItem>(check.Errors);
        }

        try
        {
            return await db.InTransactionAsync<AccountItem>(
                async token =>
                {
                    var account = Create().Value;
                    db.Accounts.Add(account);
                    await db.SaveAsync(token);
                    audit.Record("ledger.account_added", nameof(Account), account.Id, new { account.Code, Type = account.Type.ToString(), account.NameFa, account.NameEn });
                    await db.SaveAsync(token);
                    return ToItem(account, new Dictionary<long, Money>());
                },
                cancellationToken);
        }
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, CodeIndex))
        {
            return new DomainError(LedgerErrors.AccountCodeTaken, "code");
        }

        Result<Account> Create() => Account.Add((AccountType)(int)input.Type, input.Code, input.NameFa, input.NameEn);
    }

    public Task<Result<AccountItem>> RenameAsync(long id, RenameAccountRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return ChangeAsync(
            id,
            (account, _) =>
            {
                var before = new { account.NameFa, account.NameEn };
                var errors = account.Rename(input.NameFa, input.NameEn);
                if (errors.Count == 0)
                {
                    audit.Record("ledger.account_renamed", nameof(Account), id, new { account.Code, Before = before, After = new { account.NameFa, account.NameEn } });
                }

                return Task.FromResult(errors);
            },
            cancellationToken);
    }

    public Task<Result<AccountItem>> ActivateAsync(long id, CancellationToken cancellationToken) => ChangeAsync(
        id,
        (account, _) =>
        {
            account.Activate();
            audit.Record("ledger.account_activated", nameof(Account), id, new { account.Code });
            return Task.FromResult<IReadOnlyList<DomainError>>([]);
        },
        cancellationToken);

    /// <summary>Takes the account out of use, unless the system posts to it or an open year has a balance in it.</summary>
    public Task<Result<AccountItem>> DeactivateAsync(long id, CancellationToken cancellationToken) => ChangeAsync(
        id,
        async (account, token) =>
        {
            if (account.IsSystem)
            {
                return [new DomainError(LedgerErrors.AccountIsSystem)];
            }

            // Postings to every open year wait, so none adds to the account meanwhile.
            await locks.LockFiscalYearsAsync(token);
            var open = await db.FiscalYears.AsNoTracking().Where(y => y.Status == Domain.Ledger.FiscalYearStatus.Open)
                .OrderBy(y => y.StartDate).Select(y => y.Id).ToListAsync(token);
            foreach (var year in open)
            {
                await locks.LockEntryNumbersAsync(year, token);
            }

            if (await HasBalanceAsync(account, open, token))
            {
                return [new DomainError(LedgerErrors.AccountHasBalance)];
            }

            account.Deactivate();
            audit.Record("ledger.account_deactivated", nameof(Account), id, new { account.Code });
            return [];
        },
        cancellationToken);

    private async Task<Result<AccountItem>> ChangeAsync(
        long id, Func<Account, CancellationToken, Task<IReadOnlyList<DomainError>>> change, CancellationToken cancellationToken)
    {
        var changed = await db.InTransactionAsync<bool>(
            async token =>
            {
                if (await db.Accounts.SingleOrDefaultAsync(a => a.Id == id, token) is not { } account)
                {
                    return new DomainError(ErrorCodes.NotFound);
                }

                var errors = await change(account, token);
                if (errors.Count > 0)
                {
                    return Result.Failure<bool>(errors);
                }

                await db.SaveAsync(token);
                return true;
            },
            cancellationToken);
        return changed.IsSuccess
            ? (await ListAsync(null, cancellationToken)).Value.Items.Single(a => a.Id == id)
            : Result.Failure<AccountItem>(changed.Errors);
    }

    /// <summary>A balance in any fund: of each open year for income and expenses, which closing empties, and of all
    /// entries for the other accounts, which carry it on.</summary>
    private async Task<bool> HasBalanceAsync(Account account, List<long> openYears, CancellationToken token)
    {
        var sums = await db.JournalLines.AsNoTracking().Where(l => l.AccountId == account.Id)
            .Join(db.JournalEntries, l => l.JournalEntryId, e => e.Id, (l, e) => new { l.FundId, e.FiscalYearId, Net = l.DebitRials - l.CreditRials })
            .GroupBy(l => new { l.FundId, l.FiscalYearId })
            .Select(g => new { g.Key.FundId, g.Key.FiscalYearId, Net = g.Sum(l => l.Net) })
            .ToListAsync(token);
        return account.CountsWithinYear
            ? sums.Exists(s => s.Net != 0 && openYears.Contains(s.FiscalYearId))
            : sums.GroupBy(s => s.FundId).Any(f => f.Sum(s => s.Net) != 0);
    }

    /// <summary>Debits less credits by account at <paramref name="asOf"/>, without the closing entries of the year and
    /// their reversals. Income and expenses count from <paramref name="yearStart"/>.</summary>
    private async Task<Dictionary<long, Money>> BalancesAsync(long? yearId, DateOnly yearStart, DateOnly asOf, CancellationToken cancellationToken)
    {
        var entries = db.JournalEntries.Where(e => e.EntryDate <= asOf
            && !(e.FiscalYearId == yearId
                && (e.Kind == JournalEntryKind.YearClose
                    || (e.ReversesEntryId != null && db.JournalEntries.Any(r => r.Id == e.ReversesEntryId && r.Kind == JournalEntryKind.YearClose)))));
        var sums = await db.JournalLines.AsNoTracking()
            .Join(entries, l => l.JournalEntryId, e => e.Id, (l, e) => new { l.AccountId, InYear = e.EntryDate >= yearStart, Net = l.DebitRials - l.CreditRials })
            .GroupBy(l => new { l.AccountId, l.InYear })
            .Select(g => new { g.Key.AccountId, g.Key.InYear, Net = g.Sum(l => l.Net) })
            .ToListAsync(cancellationToken);
        var yearly = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.CountsWithinYear, cancellationToken);
        return sums.Where(s => s.InYear || !yearly[s.AccountId])
            .GroupBy(s => s.AccountId)
            .ToDictionary(g => g.Key, g => Money.Sum(g.Select(s => Money.FromRials(s.Net))));
    }

    private static AccountItem ToItem(Account account, IReadOnlyDictionary<long, Money>? balances)
    {
        long? balance = null;
        if (balances is not null)
        {
            var net = balances.GetValueOrDefault(account.Id);
            balance = (Account.IsCreditNormal(account.Type) ? -net : net).Rials;
        }

        return new AccountItem(
            account.Id, account.Code, account.NameFa, account.NameEn, (Contracts.Ledger.AccountType)(int)account.Type, account.IsSystem, account.IsActive, balance);
    }
}
