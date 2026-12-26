using BuildingHub.Contracts.People;
using BuildingHub.Domain.People;
using BankNumberKind = BuildingHub.Contracts.People.BankNumberKind;
using DomainKind = BuildingHub.Domain.People.BankNumberKind;

namespace BuildingHub.Web.Client.Features.Treasury;

/// <summary>A payment detail as typed (R-0027 FR-4). The server normalises the number and refuses one of another
/// shape.</summary>
public sealed class PaymentDetailDraft
{
    public BankNumberKind Kind { get; set; }

    public string? Number { get; set; }

    public string? BankName { get; set; }

    public string? HolderName { get; set; }

    public bool IsDefault { get; set; }

    public bool IsComplete => !string.IsNullOrWhiteSpace(Number) && !string.IsNullOrWhiteSpace(HolderName) && (Kind != BankNumberKind.Account || !string.IsNullOrWhiteSpace(BankName));

    /// <summary>The number is of its kind, but its check digits are wrong: a digit may be mistyped, and it can still be saved
    /// (R-0020 FR-3).</summary>
    public bool HasWrongCheckDigits =>
        BankNumbers.Normalize((DomainKind)(int)Kind, Number) is { } number && !BankNumbers.HasValidCheckDigits((DomainKind)(int)Kind, number);

    public static PaymentDetailDraft From(PaymentDetailItem detail)
    {
        ArgumentNullException.ThrowIfNull(detail);
        return new()
        {
            Kind = detail.Kind,
            Number = TreasuryText.Number(detail.Number, detail.Last4),
            BankName = detail.BankName,
            HolderName = detail.HolderName,
            IsDefault = detail.IsDefault,
        };
    }

    public SavePaymentDetailRequest ToRequest(string? code, long? approvalId) =>
        new(Kind, Number?.Trim(), Kind == BankNumberKind.Account ? BankName?.Trim() : null, HolderName?.Trim(), IsDefault, code, approvalId);
}
