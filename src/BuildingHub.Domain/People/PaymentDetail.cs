using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.People;

/// <summary>A payment detail that passed the checks of <see cref="PaymentDetail.Check"/>, with the number
/// normalised.</summary>
public sealed record CheckedPaymentDetail(BankNumberKind Kind, string Number, string? BankName, string HolderName);

/// <summary>
/// Where a building pays a service provider, or reimburses its manager (R-0027 FR-4, FR-6). A provider's belongs to the
/// building's record of them, so no other building shares it; a manager's belongs to their management term, so it never
/// passes to the next manager. One detail of each owner is the default.
/// </summary>
public sealed class PaymentDetail : TrackedEntity, ITenantOwned
{
    public const int BankNameMaxLength = 60;

    public const int HolderNameMaxLength = BuildingParty.LegalNameMaxLength;

    private PaymentDetail()
    {
        Value = "";
        HolderName = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    /// <summary>The provider's record, or null for a manager's own detail.</summary>
    public long? PartyId { get; private set; }

    /// <summary>The manager's term, or null for a provider's detail.</summary>
    public long? ManagementTermId { get; private set; }

    public BankNumberKind Kind { get; private set; }

    /// <summary>The normalised number.</summary>
    public string Value { get; private set; }

    /// <summary>What those who may not see the whole number get (FR-9).</summary>
    public string Last4 => BankNumbers.Last4(Value);

    /// <summary>The bank of an account number; null for the other kinds, whose numbers name the bank.</summary>
    public string? BankName { get; private set; }

    public string HolderName { get; private set; }

    public bool IsDefault { get; private set; }

    /// <summary>Normalises and checks what the manager entered. Wrong check digits pass: they are a warning (R-0020
    /// FR-3).</summary>
    public static Result<CheckedPaymentDetail> Check(BankNumberKind kind, string? number, string? bankName, string? holderName)
    {
        if (!Enum.IsDefined(kind))
        {
            return new DomainError(TextRules.InvalidFormat, "kind");
        }

        var errors = new List<DomainError>();
        var normalized = BankNumbers.Normalize(kind, number);
        if (normalized is null)
        {
            errors.Add(new DomainError(string.IsNullOrWhiteSpace(number) ? TextRules.Required : TextRules.InvalidFormat, "number"));
        }

        string? bank = null;
        if (kind == BankNumberKind.Account)
        {
            bank = TextRules.RequiredText(bankName, BankNameMaxLength, "bankName", errors);
        }
        else if (!string.IsNullOrWhiteSpace(bankName))
        {
            errors.Add(new DomainError(PeopleErrors.NotApplicable, "bankName"));
        }

        var holder = TextRules.RequiredText(holderName, HolderNameMaxLength, "holderName", errors);
        return errors.Count > 0
            ? Result.Failure<CheckedPaymentDetail>(errors)
            : new CheckedPaymentDetail(kind, normalized!, bank, holder);
    }

    public static PaymentDetail ForParty(long partyId, CheckedPaymentDetail detail)
    {
        var created = new PaymentDetail { PartyId = partyId };
        created.Change(detail);
        return created;
    }

    public static PaymentDetail ForTerm(long managementTermId, CheckedPaymentDetail detail)
    {
        var created = new PaymentDetail { ManagementTermId = managementTermId };
        created.Change(detail);
        return created;
    }

    public void Change(CheckedPaymentDetail detail)
    {
        ArgumentNullException.ThrowIfNull(detail);
        Kind = detail.Kind;
        BankName = detail.BankName;
        HolderName = detail.HolderName;
        Value = detail.Number;
    }

    public void SetDefault(bool isDefault) => IsDefault = isDefault;

    /// <summary>A merge of two records moved the detail to the survivor.</summary>
    public void MoveToParty(long partyId) => PartyId = partyId;
}
