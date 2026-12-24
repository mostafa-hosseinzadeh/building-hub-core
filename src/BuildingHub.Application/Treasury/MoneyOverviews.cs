using BuildingHub.Application.Buildings;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Treasury;

/// <summary>The building's money as the ledger has it now: per account, per fund, and per block for what was recorded for one
/// block (R-0012 FR-4, R-0028 FR-7, ADR 0023).</summary>
public sealed class MoneyOverviews(IAppDb db, BankAccounts accounts, TreasuryPosting treasury)
{
    public async Task<MoneyOverview> GetAsync(CancellationToken cancellationToken)
    {
        var funds = await FundsAsync(cancellationToken);
        return new MoneyOverview(
            (await accounts.ListAsync(cancellationToken)).FirstOrDefault(a => a.ActiveTo is null),
            funds.Sum(f => f.Bank),
            funds.Sum(f => f.Cash),
            funds.Sum(f => f.OwedToManagers),
            funds,
            await BlocksAsync(cancellationToken));
    }

    /// <summary>Every fund, also one without money.</summary>
    internal async Task<IReadOnlyList<FundMoney>> FundsAsync(CancellationToken cancellationToken)
    {
        var bank = await treasury.BalancesAsync(ChartOfAccounts.Bank, null, cancellationToken);
        var cash = await treasury.BalancesAsync(ChartOfAccounts.CashBox, null, cancellationToken);
        var owed = await treasury.BalancesAsync(ChartOfAccounts.PayableToManager, null, cancellationToken);
        return [.. Enum.GetValues<FundCode>().Select(f => new FundMoney(
            (Contracts.Ledger.FundCode)(int)f, bank.GetValueOrDefault(f), cash.GetValueOrDefault(f), -owed.GetValueOrDefault(f)))];
    }

    /// <summary>The lines that name a block, over all years. Closing entries name none, so they do not count. What is still
    /// owed on receivables of the block was charged and not collected.</summary>
    internal async Task<IReadOnlyList<BlockMoney>> BlocksAsync(CancellationToken cancellationToken)
    {
        var blocks = await ShownBlocks.ListAsync(db, cancellationToken);
        if (blocks.Count == 0)
        {
            return [];
        }

        var sums = await db.JournalLines.AsNoTracking().Where(l => l.BlockId != null)
            .Join(db.Accounts, l => l.AccountId, a => a.Id, (l, a) => new { l.BlockId, l.FundId, a.Type, IsReceivable = a.Code == "1200" || a.Code == "1210", Net = l.DebitRials - l.CreditRials })
            .Join(db.Funds, l => l.FundId, f => f.Id, (l, f) => new { l.BlockId, Fund = f.Code, l.Type, l.IsReceivable, l.Net })
            .GroupBy(l => new { l.BlockId, l.Fund, l.Type, l.IsReceivable })
            .Select(g => new { g.Key, Net = g.Sum(l => l.Net) })
            .ToListAsync(cancellationToken);
        var byFund = sums.ToLookup(s => (Block: s.Key.BlockId!.Value, s.Key.Fund));
        return [.. blocks.SelectMany(block => Enum.GetValues<FundCode>().Select(fund =>
            {
                var rows = byFund[(block.Id, fund)].ToList();
                var charged = -rows.Where(r => r.Key.Type == AccountType.Income).Sum(r => r.Net);
                var spent = rows.Where(r => Account.IsYearly(r.Key.Type) && r.Key.Type != AccountType.Income).Sum(r => r.Net);
                var open = rows.Where(r => r.Key.IsReceivable).Sum(r => r.Net);
                return new BlockMoney(block, (Contracts.Ledger.FundCode)(int)fund, charged, charged - open, spent, charged - spent);
            }))
            .Where(b => (b.Charged, b.Collected, b.Spent) != (0, 0, 0))];
    }
}
