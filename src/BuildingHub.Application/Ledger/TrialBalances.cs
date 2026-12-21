using BuildingHub.Application.Common;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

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
