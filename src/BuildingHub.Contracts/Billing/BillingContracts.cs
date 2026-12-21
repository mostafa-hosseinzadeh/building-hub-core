using System.Text.Json.Serialization;

namespace BuildingHub.Contracts.Billing;

/// <summary>Which months subscription periods count in, chosen once at setup.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MonthBasis>))]
public enum MonthBasis
{
    Jalali,
    Gregorian,
}

[JsonConverter(typeof(JsonStringEnumConverter<PeriodKind>))]
public enum PeriodKind
{
    Monthly,
    Quarterly,
    Annual,
}

/// <summary>Where a building's subscription stands (R-0026 FR-6 to FR-8).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SubscriptionState>))]
public enum SubscriptionState
{
    NotRequired,
    Free,
    Trial,
    Active,
    Grace,
    Unpaid,
}

[JsonConverter(typeof(JsonStringEnumConverter<ClaimState>))]
public enum ClaimState
{
    Submitted,
    NeedsInformation,
    Accepted,
    Rejected,
}

/// <summary>A building's subscription today. <c>CoveredThrough</c> is the last day of the trial or of the last
/// accepted period, whichever is later; <c>DaysLeft</c> counts to the end of the trial or period, or in grace to the
/// end of grace (0 on the last day).</summary>
public sealed record SubscriptionStatusItem(
    SubscriptionState State,
    DateOnly? TrialEndsOn,
    DateOnly? PaidThrough,
    DateOnly? CoveredThrough,
    DateOnly? GraceEndsOn,
    int? DaysLeft);

/// <summary>A period kind the manager can claim now: its price, the fee for the building's active apartments, and the
/// days the period would cover if the claim were accepted today.</summary>
public sealed record SubscriptionOffer(PeriodKind Kind, long PricePerApartmentMonth, long Fee, DateOnly StartsOn, DateOnly EndsOn);

/// <summary>A subscription payment claim (R-0026 FR-4, FR-5); amounts in whole rials. <c>PeriodId</c> is the accepted
/// period; <c>Receipt</c> the file the manager attached.</summary>
public sealed record SubscriptionClaimItem(
    long Id,
    long BuildingId,
    string? BuildingRoute,
    string BuildingName,
    PeriodKind Kind,
    int ApartmentCount,
    long PricePerApartmentMonth,
    long Fee,
    long Amount,
    DateOnly PaidOn,
    string Reference,
    string? Note,
    DateOnly RegisteredOn,
    DateTimeOffset RegisteredAt,
    long TicketId,
    ClaimState State,
    DateTimeOffset? DecidedAt,
    string? Reason,
    long? PeriodId,
    Files.FileItem? Receipt = null);

/// <summary>An accepted period; its receipt is at <c>billing/periods/{id}/receipt</c>.</summary>
public sealed record SubscriptionPeriodItem(long Id, long ClaimId, PeriodKind Kind, DateOnly StartsOn, DateOnly EndsOn, long Fee, long Amount, DateTimeOffset AcceptedAt);

/// <summary>The manager's subscription page (R-0026 FR-6).</summary>
public sealed record SubscriptionResponse(
    SubscriptionStatusItem Status,
    MonthBasis MonthBasis,
    int ActiveApartments,
    IReadOnlyList<SubscriptionOffer> Offers,
    IReadOnlyList<SubscriptionClaimItem> Claims,
    IReadOnlyList<SubscriptionPeriodItem> Periods,
    DepositAccountItem? DepositAccount);

/// <summary>The operator's account that managers pay the subscription into: <c>Iban</c> as <c>IR</c> and 24 digits.</summary>
public sealed record DepositAccountItem(string Iban, string Holder);

/// <summary>The manager's claim (R-0026 FR-4): <c>Amount</c> in whole rials as paid, <c>Reference</c> the bank's
/// tracking number or a description of the payment. The receipt image comes with milestone M2.</summary>
public sealed record RegisterSubscriptionClaimRequest(PeriodKind Kind, long Amount, DateOnly PaidOn, string Reference, string? Note, long? ReceiptFileId = null);

/// <summary>The administrator's message with a claim decision: optional when accepting, required as the reason when
/// rejecting and as the question when asking for more information. It is written into the claim's ticket.</summary>
public sealed record SubscriptionClaimDecisionRequest(string? Message);

/// <summary>One period kind's price from <c>EffectiveFrom</c> on: whole rials per active apartment per month.</summary>
public sealed record SubscriptionPriceItem(PeriodKind Kind, long PricePerApartmentMonth, bool Offered, DateOnly EffectiveFrom);

/// <summary>The installation's subscription settings (R-0026 FR-1 to FR-3, FR-7). <c>Prices</c> are those in effect
/// today, <c>UpcomingPrices</c> those that take effect later.</summary>
public sealed record BillingSettingsResponse(
    bool SubscriptionRequired,
    int TrialDays,
    int GraceDays,
    int? FreeBelowApartments,
    MonthBasis MonthBasis,
    IReadOnlyList<SubscriptionPriceItem> Prices,
    IReadOnlyList<SubscriptionPriceItem> UpcomingPrices,
    DepositAccountItem? DepositAccount);

/// <summary><c>FreeBelowApartments</c> null turns the free limit off. <c>DepositIban</c> and
/// <c>DepositAccountHolder</c> are set together, or both left empty to show managers no account.</summary>
public sealed record UpdateBillingSettingsRequest(
    bool SubscriptionRequired, int TrialDays, int GraceDays, int? FreeBelowApartments, string? DepositIban, string? DepositAccountHolder);

/// <summary>A new price for one period kind; it applies to periods that start from tomorrow on (R-0026 FR-1).</summary>
public sealed record SetSubscriptionPriceRequest(PeriodKind Kind, long PricePerApartmentMonth, bool Offered);

/// <summary>One building's subscription for the administrator. <c>Required</c> null follows the installation.</summary>
public sealed record BuildingSubscriptionResponse(
    long BuildingId,
    string? Route,
    string Name,
    bool? Required,
    int ActiveApartments,
    SubscriptionStatusItem Status,
    IReadOnlyList<SubscriptionClaimItem> Claims,
    IReadOnlyList<SubscriptionPeriodItem> Periods);

/// <summary>Requires a subscription of one building (true), frees it (false), or follows the installation (null).</summary>
public sealed record SetSubscriptionRequirementRequest(bool? Required);

/// <summary>The trial's new last day (R-0026 FR-3).</summary>
public sealed record SetTrialEndRequest(DateOnly TrialEndsOn);

/// <summary>The subscription as a member of the building sees it, for the banner (R-0026 FR-6 to FR-8): the manager
/// sees it from 14 days before the end and in grace, every member once it is unpaid.</summary>
public sealed record SubscriptionNotice(SubscriptionState State, DateOnly? EndsOn, int? DaysLeft);
