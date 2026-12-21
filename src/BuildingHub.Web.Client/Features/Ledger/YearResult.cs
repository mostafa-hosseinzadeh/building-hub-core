using BuildingHub.Contracts.Ledger;

namespace BuildingHub.Web.Client.Features.Ledger;

/// <summary>The income and expenses of a fund in a year, which closing the year moves to the fund's balance (R-0007
/// FR-7), worked out from the trial balance. Net amounts, so the closing entries of a year that was reopened, and
/// their reversals, cancel out.</summary>
public sealed record YearResult(FundCode Fund, long Income, long Expenses)
{
    public long ToBalance => Income - Expenses;

    /// <summary>The funds closing posts an entry for: those with an income or expense account that has a balance.</summary>
    public static IReadOnlyList<YearResult> From(TrialBalanceResponse balance)
    {
        ArgumentNullException.ThrowIfNull(balance);
        return
        [
            .. balance.Items
                .Where(i => i.Type is not (AccountType.Asset or AccountType.Liability or AccountType.FundBalance) && i.Debit != i.Credit)
                .GroupBy(i => i.Fund)
                .OrderBy(g => g.Key)
                .Select(g => new YearResult(
                    g.Key,
                    g.Where(i => i.Type == AccountType.Income).Sum(i => i.Credit - i.Debit),
                    g.Where(i => i.Type != AccountType.Income).Sum(i => i.Debit - i.Credit))),
        ];
    }
}
