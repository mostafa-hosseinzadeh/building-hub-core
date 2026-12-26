using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.Treasury;

namespace BuildingHub.Web.Client.Features.Treasury;

/// <summary>Income other than charges, as typed (R-0012 FR-3).</summary>
public sealed class OtherIncomeDraft
{
    public DateOnly? Date { get; set; }

    public long? Amount { get; set; }

    public long? AccountId { get; set; }

    public FundCode Fund { get; set; } = FundCode.Owner;

    public long? BlockId { get; set; }

    public string? Description { get; set; }

    public MoneyAccountKind ReceivedIn { get; set; }

    public bool IsComplete => Date is not null && Amount > 0 && AccountId is not null && !string.IsNullOrWhiteSpace(Description);

    public RecordOtherIncomeRequest ToRequest(IReadOnlyList<long>? files) =>
        new(Date!.Value, AccountId!.Value, Fund, Amount!.Value, Description!.Trim(), ReceivedIn, BlockId, files);
}
