using System.Text.Json.Serialization;

namespace BuildingHub.Contracts.People;

/// <summary>A kind of service, such as cleaning (R-0027 FR-1). Every building uses the same list.</summary>
public sealed record ServiceCategoryItem(long Id, string NameFa, string NameEn);

/// <summary>Adds a service category; the administrator does this for all buildings.</summary>
public sealed record AddServiceCategoryRequest(string? NameFa, string? NameEn);

/// <summary>What a bank number is: an IBAN (<c>IR</c> and 24 digits), a card (16 digits) or an account number (5 to 24
/// digits, with the bank's name).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BankNumberKind>))]
public enum BankNumberKind
{
    Iban,
    Card,
    Account,
}

/// <summary>Whose the same number is as well (R-0027 FR-7).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SameNumberOwner>))]
public enum SameNumberOwner
{
    /// <summary>The building's current manager.</summary>
    Manager,

    PastManager,

    /// <summary>A record with a tenure, an auditor assignment or an account.</summary>
    Member,

    /// <summary>Another provider, perhaps the same one recorded twice.</summary>
    Provider,
}

/// <summary>Someone else in the building with the same number; <c>PartyId</c> is null for managers.</summary>
public sealed record SameNumberItem(SameNumberOwner Owner, long? PartyId, string? DisplayName);

/// <summary>
/// Where the building pays a provider or reimburses a manager (R-0027 FR-4, FR-6). <c>Number</c> is normalised and given
/// to the active manager and the auditor only; everyone else gets <c>Last4</c> (FR-9), without the two warnings:
/// <c>CheckDigitsWrong</c> (R-0020 FR-3) and <c>SameAs</c>.
/// </summary>
public sealed record PaymentDetailItem(
    long Id,
    BankNumberKind Kind,
    string? Number,
    string Last4,
    string? BankName,
    string HolderName,
    bool IsDefault,
    bool CheckDigitsWrong,
    IReadOnlyList<SameNumberItem> SameAs);

/// <summary>Adds or changes a payment detail, with a current TOTP code. The first detail is the default whatever
/// <c>IsDefault</c> says.</summary>
public sealed record SavePaymentDetailRequest(
    BankNumberKind Kind,
    string? Number,
    string? BankName,
    string? HolderName,
    bool IsDefault,
    string? TotpCode,
    long? ApprovalId = null);

/// <summary>Confirms making a payment detail the default, or deleting it, with a current TOTP code.</summary>
public sealed record PaymentDetailCodeRequest(string? TotpCode, long? ApprovalId = null);

/// <summary>Someone to contact at a company; a phone of any kind.</summary>
public sealed record ProviderContact(string? Name, string? Role, string? Phone);

/// <summary>A provider in the list. <c>Phone</c> is the mobile of a person and the phone of a company.</summary>
public sealed record ProviderSummary(
    long Id,
    PartyKind Kind,
    string DisplayName,
    string? Phone,
    IReadOnlyList<ServiceCategoryItem> Categories,
    DefaultPaymentDetail? DefaultDetail);

/// <summary>The default payment detail in a list; <c>Number</c> as in <see cref="PaymentDetailItem"/>.</summary>
public sealed record DefaultPaymentDetail(BankNumberKind Kind, string? Number, string Last4);

/// <summary>A provider: the building's record of a person or company, with what the building needs to pay it. A person
/// has no <c>Phone</c>, <c>Address</c> or <c>Contacts</c>.</summary>
public sealed record ProviderDetails(
    PartySummary Party,
    string? Phone,
    string? Address,
    IReadOnlyList<ServiceCategoryItem> Categories,
    IReadOnlyList<ProviderContact> Contacts,
    IReadOnlyList<PaymentDetailItem> PaymentDetails);

/// <summary>Records a provider, or makes a record of the building one (R-0027 FR-1 to FR-3). <c>Party</c> is checked as
/// any record is; <c>CategoryIds</c> has at least one. <c>Contacts</c> replaces the ones before.</summary>
public sealed record SaveProviderRequest(
    SavePartyRequest Party,
    string? Phone,
    string? Address,
    IReadOnlyList<long>? CategoryIds,
    IReadOnlyList<ProviderContact>? Contacts);

/// <summary>The saved provider, and as warnings the building's other records with the same national code, and other
/// companies with the same name.</summary>
public sealed record SaveProviderResponse(ProviderDetails Provider, IReadOnlyList<PartyReference> SameNationalCode, IReadOnlyList<PartyReference> SameName);

/// <summary>A manager's own payment details for one of their terms (R-0027 FR-6). <c>EndedAt</c> is null for the
/// active manager.</summary>
public sealed record ManagerPaymentDetails(
    long ManagementTermId,
    string? ManagerName,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    bool IsMine,
    IReadOnlyList<PaymentDetailItem> PaymentDetails);

[JsonConverter(typeof(JsonStringEnumConverter<PaymentDetailAction>))]
public enum PaymentDetailAction
{
    Added,
    Changed,
    MadeDefault,
    Deleted,

    /// <summary>A merge of two records brought it.</summary>
    Moved,
}

/// <summary>A number as a notice shows it, to everyone.</summary>
public sealed record MaskedNumber(BankNumberKind Kind, string Last4);

/// <summary>
/// A change of payment details in the last 30 days, for the auditor's notice (R-0027 FR-7). <c>PartyId</c> is the
/// provider, or null when a manager changed their own; <c>OwnerName</c> is null when the record is gone since. <c>IsDefault</c>
/// says whether the building paid to that detail by default after the change.
/// </summary>
public sealed record PaymentDetailChange(
    DateTimeOffset ChangedAt,
    DateTimeOffset ShownUntil,
    string? ChangedByName,
    PaymentDetailAction Action,
    long? PartyId,
    string? OwnerName,
    MaskedNumber? From,
    MaskedNumber? To,
    bool IsDefault);
