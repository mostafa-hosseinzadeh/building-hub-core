using BuildingHub.Contracts.Ledger;

namespace BuildingHub.Web.Client.Features.Ledger;

/// <summary>A line of the adjusting entry being written; it has a debit or a credit.</summary>
public sealed class AdjustingLineDraft
{
    public AccountItem? Account { get; set; }

    public FundCode Fund { get; set; } = FundCode.ResidentOperating;

    /// <summary>Null for the whole building (R-0028 FR-7).</summary>
    public long? BlockId { get; set; }

    public long? Debit { get; set; }

    public long? Credit { get; set; }

    /// <summary>Exactly one side has an amount above zero.</summary>
    public bool HasAmount => Debit is null or >= 0 && Credit is null or >= 0 && (Debit > 0) != (Credit > 0);

    public bool IsEmpty => Account is null && Debit is null && Credit is null;
}

/// <summary>The debits and credits of one fund. Each fund balances on its own (R-0007 FR-3, AC-1).</summary>
public sealed record FundBalance(FundCode Fund, long Debit, long Credit)
{
    public long Difference => Debit - Credit;
}

/// <summary>The adjusting entry being written (R-0007 FR-9).</summary>
public sealed class AdjustingEntryDraft
{
    /// <summary>The accounts whose own forms keep them equal to the records behind them; the server refuses them too
    /// (<c>ChartOfAccounts.AllowsAdjusting</c>).</summary>
    private static readonly HashSet<string> KeptByForms = ["1200", "1210", "2100", "2110", "2200"];

    public DateOnly? Date { get; set; }

    public string? Reason { get; set; }

    public List<AdjustingLineDraft> Lines { get; } = [new(), new()];

    public static bool CanUse(AccountItem account)
    {
        ArgumentNullException.ThrowIfNull(account);
        return account.IsActive && account.Type != AccountType.FundBalance && !KeptByForms.Contains(account.Code);
    }

    /// <summary>The totals of the funds the lines name, in the order of the funds.</summary>
    public IReadOnlyList<FundBalance> Balances =>
        [.. Lines.Where(l => l.HasAmount).GroupBy(l => l.Fund).OrderBy(g => g.Key).Select(g => new FundBalance(g.Key, g.Sum(l => l.Debit ?? 0), g.Sum(l => l.Credit ?? 0)))];

    public bool IsBalanced => Balances is { Count: > 0 } balances && balances.All(b => b.Difference == 0);

    public bool IsComplete => Date is not null && !string.IsNullOrWhiteSpace(Reason) && Lines.TrueForAll(l => l.Account is not null && l.HasAmount);

    /// <summary>The request, once <see cref="IsComplete"/>.</summary>
    public PostAdjustingEntryRequest ToRequest() =>
        new(Date!.Value, Reason!.Trim(), [.. Lines.Select(l => new AdjustingLine(l.Account!.Code, l.Fund, l.Debit ?? 0, l.Credit ?? 0, l.BlockId))]);
}
