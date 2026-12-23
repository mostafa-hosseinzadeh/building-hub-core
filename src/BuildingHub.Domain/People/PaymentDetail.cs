using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.People;

/// <summary>A bank number as the database keeps it (R-0020 NFR-2): in plain text, or encrypted with an HMAC to find it
/// by. The last four characters are kept beside it for those who may not see the rest (R-0027 FR-9).</summary>
public sealed record StoredBankNumber(string LookupKey, string Value, bool IsEncrypted, string Last4);

/// <summary>A row with a bank number stored as <see cref="StoredBankNumber"/> says. The encryption job converts every such
/// table (R-0020 NFR-2).</summary>
public interface IHoldsBankNumber
{
    long Id { get; }

    string LookupKey { get; }

    string Value { get; }

    bool IsEncrypted { get; }
}

/// <summary>A payment detail that passed the checks of <see cref="PaymentDetail.Check"/>, with the number
/// normalised.</summary>
public sealed record CheckedPaymentDetail(BankNumberKind Kind, string Number, string? BankName, string HolderName);

/// <summary>
/// Where a building pays a service provider, or reimburses its manager (R-0027 FR-4, FR-6). A provider's belongs to the
/// building's record of them, so no other building shares it; a manager's belongs to their management term, so it never
/// passes to the next manager. One detail of each owner is the default.
/// </summary>
public sealed class PaymentDetail : TrackedEntity, ITenantOwned, IHoldsBankNumber
{
    public const int BankNameMaxLength = 60;

    public const int HolderNameMaxLength = BuildingParty.LegalNameMaxLength;

    private PaymentDetail()
    {
        LookupKey = "";
        Value = "";
        Last4 = "";
        HolderName = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    /// <summary>The provider's record, or null for a manager's own detail.</summary>
    public long? PartyId { get; private set; }

    /// <summary>The manager's term, or null for a provider's detail.</summary>
    public long? ManagementTermId { get; private set; }

    public BankNumberKind Kind { get; private set; }

    /// <summary>What the number is found by: the normalised number, or its HMAC when it is encrypted.</summary>
    public string LookupKey { get; private set; }

    public string Value { get; private set; }

    public bool IsEncrypted { get; private set; }

    public string Last4 { get; private set; }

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

    public static PaymentDetail ForParty(long partyId, CheckedPaymentDetail detail, StoredBankNumber stored)
    {
        var created = new PaymentDetail { PartyId = partyId };
        created.Change(detail, stored);
        return created;
    }

    public static PaymentDetail ForTerm(long managementTermId, CheckedPaymentDetail detail, StoredBankNumber stored)
    {
        var created = new PaymentDetail { ManagementTermId = managementTermId };
        created.Change(detail, stored);
        return created;
    }

    public void Change(CheckedPaymentDetail detail, StoredBankNumber stored)
    {
        ArgumentNullException.ThrowIfNull(detail);
        ArgumentNullException.ThrowIfNull(stored);
        Kind = detail.Kind;
        BankName = detail.BankName;
        HolderName = detail.HolderName;
        (LookupKey, Value, IsEncrypted, Last4) = (stored.LookupKey, stored.Value, stored.IsEncrypted, stored.Last4);
    }

    public void SetDefault(bool isDefault) => IsDefault = isDefault;

    /// <summary>A merge of two records moved the detail to the survivor.</summary>
    public void MoveToParty(long partyId) => PartyId = partyId;
}
