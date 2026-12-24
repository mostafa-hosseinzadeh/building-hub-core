using BuildingHub.Application.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Treasury;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Ledger;

/// <summary>Something wrong in the ledger: the rule, the row's type and its id.</summary>
public sealed record LedgerFinding(string Rule, string EntityType, long EntityId);

/// <summary>Checks the whole ledger of the current building (R-0007 NFR-1). The posting service and the database keep
/// these rules on every write, so a finding means that rows were changed around them: it is an incident
/// (docs/deployment/README.md).</summary>
public sealed class LedgerConsistency(IAppDb db)
{
    public async Task<IReadOnlyList<LedgerFinding>> CheckAsync(CancellationToken cancellationToken)
    {
        var findings = new List<LedgerFinding>();

        // Every entry balances within each fund, so the trial balance per fund is zero for any period.
        var unbalanced = await db.JournalLines.AsNoTracking()
            .GroupBy(l => new { l.JournalEntryId, l.FundId })
            .Where(g => g.Sum(l => l.DebitRials) != g.Sum(l => l.CreditRials))
            .Select(g => g.Key.JournalEntryId).Distinct().ToListAsync(cancellationToken);
        Add("fund_unbalanced", nameof(JournalEntry), unbalanced);
        Add("without_lines", nameof(JournalEntry), await db.JournalEntries.AsNoTracking().Where(e => !e.Lines.Any()).Select(e => e.Id).ToListAsync(cancellationToken));
        Add("outside_its_year", nameof(JournalEntry), await db.JournalEntries.AsNoTracking()
            .Where(e => !db.FiscalYears.Any(y => y.Id == e.FiscalYearId && y.StartDate <= e.EntryDate && e.EntryDate <= y.EndDate))
            .Select(e => e.Id).ToListAsync(cancellationToken));

        // The numbers of a year are unique, so they have no gap when they start at 1 and there are as many as the last.
        var years = await db.FiscalYears.AsNoTracking().Include(y => y.Numbers).OrderBy(y => y.StartDate).ToListAsync(cancellationToken);
        var numbers = await db.JournalEntries.AsNoTracking().GroupBy(e => e.FiscalYearId)
            .Select(g => new { g.Key, Count = g.LongCount(), First = g.Min(e => e.Number), Last = g.Max(e => e.Number) })
            .ToDictionaryAsync(g => g.Key, cancellationToken);
        Add("number_gap", nameof(FiscalYear), years
            .Where(y => numbers.TryGetValue(y.Id, out var n)
                ? n.First != 1 || n.Last != n.Count || y.Numbers.NextNumber != n.Last + 1
                : y.Numbers.NextNumber != 1)
            .Select(y => y.Id));
        Add("year_gap", nameof(FiscalYear), years.Zip(years.Skip(1)).Where(p => p.Second.StartDate != p.First.EndDate.AddDays(1)).Select(p => p.Second.Id));

        // Closing left no income or expenses in a closed year.
        var results = await db.JournalLines.AsNoTracking()
            .Join(db.JournalEntries, l => l.JournalEntryId, e => e.Id, (l, e) => new { l.AccountId, l.FundId, e.FiscalYearId, Net = l.DebitRials - l.CreditRials })
            .Where(l => db.FiscalYears.Any(y => y.Id == l.FiscalYearId && y.Status == FiscalYearStatus.Closed))
            .GroupBy(l => new { l.AccountId, l.FundId, l.FiscalYearId })
            .Where(g => g.Sum(l => l.Net) != 0)
            .Select(g => new { g.Key.AccountId, g.Key.FiscalYearId })
            .ToListAsync(cancellationToken);
        var yearly = (await db.Accounts.AsNoTracking().ToListAsync(cancellationToken)).Where(a => a.CountsWithinYear).Select(a => a.Id).ToHashSet();
        Add("closed_with_result", nameof(FiscalYear), results.Where(r => yearly.Contains(r.AccountId)).Select(r => r.FiscalYearId).Distinct());

        // Lines of the bank and the cash box, and no others, name a money account of that kind, and a replaced bank account
        // has nothing left (R-0029 FR-5, AC-8).
        var (bank, cash) = (MoneyAccountKind.Bank, MoneyAccountKind.CashBox);
        Add("money_account", nameof(JournalLine), await db.JournalLines.AsNoTracking()
            .Where(l => db.Accounts.Any(a => a.Id == l.AccountId && a.Code == ChartOfAccounts.Bank)
                ? !db.MoneyAccounts.Any(m => m.Id == l.MoneyAccountId && m.Kind == bank)
                : db.Accounts.Any(a => a.Id == l.AccountId && a.Code == ChartOfAccounts.CashBox)
                    ? !db.MoneyAccounts.Any(m => m.Id == l.MoneyAccountId && m.Kind == cash)
                    : l.MoneyAccountId != null)
            .Select(l => l.Id).ToListAsync(cancellationToken));
        var replaced = await db.JournalLines.AsNoTracking()
            .Where(l => db.MoneyAccounts.Any(m => m.Id == l.MoneyAccountId && m.ActiveTo != null))
            .GroupBy(l => new { l.MoneyAccountId, l.FundId })
            .Where(g => g.Sum(l => l.DebitRials) != g.Sum(l => l.CreditRials))
            .Select(g => g.Key.MoneyAccountId!.Value).Distinct().ToListAsync(cancellationToken);
        Add("replaced_account_not_empty", nameof(MoneyAccount), replaced);

        // What each tenure owes in the ledger is the sum of its open debts, fund by fund (ADR 0005, R-0008 FR-9).
        var owed = await db.JournalLines.AsNoTracking()
            .Where(l => db.Accounts.Any(a => a.Id == l.AccountId && (a.Code == ChartOfAccounts.ReceivableFromResidents || a.Code == ChartOfAccounts.ReceivableFromOwners)))
            .Join(db.Funds, l => l.FundId, f => f.Id, (l, f) => new { l.TenureId, Fund = f.Code, Net = l.DebitRials - l.CreditRials })
            .GroupBy(l => new { l.TenureId, l.Fund })
            .Select(g => new { g.Key.TenureId, g.Key.Fund, Net = g.Sum(l => l.Net) })
            .ToListAsync(cancellationToken);
        var debts = await db.Obligations.AsNoTracking().Where(o => !o.IsCancelled)
            .GroupBy(o => new { o.TenureId, o.Fund })
            .Select(g => new { TenureId = (long?)g.Key.TenureId, g.Key.Fund, Net = g.Sum(o => o.AmountRials - o.PaidRials) })
            .ToListAsync(cancellationToken);
        Add("debts_differ", nameof(Tenure), owed.Select(o => (o.TenureId, o.Fund, o.Net)).Concat(debts.Select(d => (d.TenureId, d.Fund, Net: -d.Net)))
            .GroupBy(d => (d.TenureId, d.Fund))
            .Where(g => g.Sum(d => d.Net) != 0)
            .Select(g => g.Key.TenureId ?? 0).Distinct());
        return findings;

        void Add(string rule, string type, IEnumerable<long> ids) => findings.AddRange(ids.Select(id => new LedgerFinding(rule, type, id)));
    }
}
