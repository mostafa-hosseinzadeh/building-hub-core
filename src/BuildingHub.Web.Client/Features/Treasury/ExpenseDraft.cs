using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.Treasury;

namespace BuildingHub.Web.Client.Features.Treasury;

/// <summary>What an expense would leave short, worked out before it is saved: how much the block or the fund has now, and by
/// how much the expense goes over it, in rials.</summary>
public sealed record Shortage(long Available, long Missing);

/// <summary>An expense as typed (R-0012 FR-1): for the whole building or one block, paid to a provider or to someone the
/// building pays once.</summary>
public sealed class ExpenseDraft
{
    public DateOnly? Date { get; set; }

    public long? Amount { get; set; }

    public long? CategoryId { get; set; }

    public FundCode Fund { get; set; } = FundCode.ResidentOperating;

    public long? BlockId { get; set; }

    public string? Description { get; set; }

    public PaidFrom PaidFrom { get; set; }

    public bool IsOneOff { get; set; }

    public long? ProviderId { get; set; }

    /// <summary>The provider's detail the money went to; none for cash.</summary>
    public long? PaymentDetailId { get; set; }

    public string? PayeeName { get; set; }

    public bool HasPayee => IsOneOff ? !string.IsNullOrWhiteSpace(PayeeName) : ProviderId is not null;

    public bool IsComplete => Date is not null && Amount > 0 && CategoryId is not null && !string.IsNullOrWhiteSpace(Description) && HasPayee;

    /// <summary>Whether anything was typed, so leaving the form asks first.</summary>
    public bool IsDirty => Amount is not null || CategoryId is not null || !string.IsNullOrWhiteSpace(Description) || ProviderId is not null || !string.IsNullOrWhiteSpace(PayeeName);

    /// <summary>The block spends more of the fund than was charged to it (R-0028 FR-7, AC-4), as the server works it out
    /// after saving; null when it does not, or for the whole building.</summary>
    public Shortage? BlockShortage(MoneyOverview money, IReadOnlyList<BlockReference> blocks)
    {
        ArgumentNullException.ThrowIfNull(money);
        if (BlockId is not { } id || !blocks.Any(b => b.Id == id))
        {
            return null;
        }

        return Over(money.Blocks.FirstOrDefault(b => b.Block.Id == id && b.Fund == Fund)?.Left ?? 0);
    }

    /// <summary>The fund has less money than the expense and its debt to managers take. Paid by the manager, the expense adds
    /// to that debt.</summary>
    public Shortage? FundShortage(MoneyOverview money)
    {
        ArgumentNullException.ThrowIfNull(money);
        return money.Funds.FirstOrDefault(f => f.Fund == Fund) is { } fund ? Over(fund.Bank + fund.Cash - fund.OwedToManagers) : null;
    }

    public RecordExpenseRequest ToRequest(IReadOnlyList<long>? files) => new(
        Date!.Value,
        CategoryId!.Value,
        Fund,
        Amount!.Value,
        Description!.Trim(),
        PaidFrom,
        BlockId,
        IsOneOff ? null : ProviderId,
        IsOneOff || PaidFrom == PaidFrom.CashBox ? null : PaymentDetailId,
        IsOneOff ? PayeeName!.Trim() : null,
        files);

    private Shortage? Over(long available) => Amount is > 0 and var amount && amount > available ? new Shortage(available, amount - available) : null;
}
