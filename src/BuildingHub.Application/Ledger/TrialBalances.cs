using BuildingHub.Application.Common;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;
using AccountType = BuildingHub.Domain.Ledger.AccountType;
using FundCode = BuildingHub.Domain.Ledger.FundCode;

namespace BuildingHub.Application.Ledger;

/// <summary>The debits and credits posted to one account in one fund.</summary>
public sealed record TrialBalanceRow(string AccountCode, string NameFa, string NameEn, AccountType Type, FundCode Fund, Money Debit, Money Credit)
{
    /// <summary>Debits less credits.</summary>
    public Money Balance => Debit - Credit;
}

/// <summary>The trial balance of a period: a row per account and fund with entries, by account code.</summary>
public sealed record TrialBalance(DateRange Period, IReadOnlyList<TrialBalanceRow> Rows)
{
    /// <summary>Debits less credits of a fund; always zero, since every entry balances within each fund (R-0007
    /// NFR-1).</summary>
    public Money BalanceOf(FundCode fund) => Money.Sum(Rows.Where(r => r.Fund == fund).Select(r => r.Balance));
}

/// <summary>Reads trial balances from the ledger, the single source of data (R-0007 FR-6). A period is any range of
/// days: months, seasons and fiscal years are only boundaries.</summary>
public sealed class TrialBalances(IAppDb db)
{
    /// <summary>The trial balance from one day to another, as the API answers it.</summary>
    public async Task<Result<TrialBalanceResponse>> GetAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        var errors = new List<DomainError>();
        if (from is null)
        {
            errors.Add(new DomainError(TextRules.Required, "from"));
        }

        if (to is null)
        {
            errors.Add(new DomainError(TextRules.Required, "to"));
        }
        else if (to < from)
        {
            errors.Add(new DomainError(PeopleErrors.EndBeforeStart, "to"));
        }

        if (errors.Count > 0)
        {
            return Result.Failure<TrialBalanceResponse>(errors);
        }

        var balance = await GetAsync(new DateRange(from!.Value, to!.Value), cancellationToken);
        return new TrialBalanceResponse(from.Value, to.Value, [.. balance.Rows.Select(r => new TrialBalanceItem(
            r.AccountCode,
            r.NameFa,
            r.NameEn,
            (Contracts.Ledger.AccountType)(int)r.Type,
            (Contracts.Ledger.FundCode)(int)r.Fund,
            r.Debit.Rials,
            r.Credit.Rials))]);
    }

    public async Task<TrialBalance> GetAsync(DateRange period, CancellationToken cancellationToken)
    {
        var entries = db.JournalEntries.Where(e => e.EntryDate >= period.Start && e.EntryDate <= period.End);
        var sums = await db.JournalLines.AsNoTracking()
            .Join(entries, l => l.JournalEntryId, e => e.Id, (l, _) => l)
            .GroupBy(l => new { l.AccountId, l.FundId })
            .Select(g => new { g.Key.AccountId, g.Key.FundId, Debit = g.Sum(l => l.DebitRials), Credit = g.Sum(l => l.CreditRials) })
            .ToListAsync(cancellationToken);
        var accounts = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Id, cancellationToken);
        var funds = await db.Funds.AsNoTracking().ToDictionaryAsync(f => f.Id, f => f.Code, cancellationToken);
        var rows = sums
            .Select(s => (Account: accounts[s.AccountId], Fund: funds[s.FundId], s.Debit, s.Credit))
            .OrderBy(s => s.Account.Code, StringComparer.Ordinal).ThenBy(s => s.Fund)
            .Select(s => new TrialBalanceRow(
                s.Account.Code, s.Account.NameFa, s.Account.NameEn, s.Account.Type, s.Fund, Money.FromRials(s.Debit), Money.FromRials(s.Credit)))
            .ToList();
        return new TrialBalance(period, rows);
    }
}
