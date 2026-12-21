using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Billing;

/// <summary>Where a subscription claim stands (R-0026 FR-4, FR-5).</summary>
public enum ClaimState
{
    /// <summary>Registered by the manager; waiting for the administrator.</summary>
    Submitted,

    /// <summary>The administrator asked for more in the claim's ticket; still open.</summary>
    NeedsInformation,

    Accepted,

    Rejected,
}

/// <summary>
/// A manager's subscription payment claim (<c>Billing.SubscriptionClaim</c>, R-0026 FR-4): the period kind, the
/// amount paid, the payment date and reference, and a note. The fee is fixed when the claim is registered, from the
/// price in effect on the day the period would start and the building's active apartments that day (FR-1). The claim
/// is linked to a ticket of the category <c>Subscription</c> (R-0024), where it is discussed. It may carry the payment's
/// receipt as a file, which is evidence of the operator's money and never deleted (R-0017 FR-5). Building-owned.
/// </summary>
public sealed class SubscriptionClaim : TrackedEntity, ITenantOwned
{
    public const int ReferenceMaxLength = 100;
    public const int NoteMaxLength = 1000;
    public const int ReasonMaxLength = 1000;

    private SubscriptionClaim()
    {
        Reference = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public PeriodKind Kind { get; private set; }

    /// <summary>Active apartments on the day the claim was registered.</summary>
    public int ApartmentCount { get; private set; }

    public Money PricePerApartmentMonth { get; private set; }

    /// <summary>What the period costs: price times apartments times months (FR-1).</summary>
    public Money Fee { get; private set; }

    /// <summary>What the manager says they paid.</summary>
    public Money Amount { get; private set; }

    public DateOnly PaidOn { get; private set; }

    public string Reference { get; private set; }

    public string? Note { get; private set; }

    /// <summary>The payment's receipt; null when the reference and note stand for it.</summary>
    public long? ReceiptFileId { get; private set; }

    /// <summary>The claim's start (FR-5): the platform day it was registered.</summary>
    public DateOnly RegisteredOn { get; private set; }

    public DateTimeOffset RegisteredAt { get; private set; }

    public long RegisteredByUserId { get; private set; }

    public long TicketId { get; private set; }

    public ClaimState State { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    public long? DecidedByUserId { get; private set; }

    /// <summary>The administrator's reason for a rejection.</summary>
    public string? Reason { get; private set; }

    public bool IsOpen => State is ClaimState.Submitted or ClaimState.NeedsInformation;

    /// <summary>Checks the manager's input; the fee and ticket come from the use case.</summary>
    public static List<DomainError> Check(long amount, DateOnly paidOn, string? reference, string? note, DateOnly today)
    {
        var errors = new List<DomainError>();
        if (amount <= 0 || amount > SubscriptionPrice.MaxPricePerApartmentMonth * 1000)
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "amount"));
        }

        if (paidOn > today || paidOn < today.AddYears(-1))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "paidOn"));
        }

        TextRules.RequiredText(reference, ReferenceMaxLength, "reference", errors);
        TextRules.OptionalText(note, NoteMaxLength, "note", errors);
        return errors;
    }

    public static Result<SubscriptionClaim> Register(
        SubscriptionPrice price,
        int apartmentCount,
        long amount,
        DateOnly paidOn,
        string? reference,
        string? note,
        long ticketId,
        long userId,
        DateOnly today,
        DateTimeOffset now,
        long? receiptFileId = null)
    {
        ArgumentNullException.ThrowIfNull(price);
        var errors = Check(amount, paidOn, reference, note, today);
        if (!price.Offered)
        {
            errors.Add(new DomainError(BillingErrors.PeriodNotOffered, "kind"));
        }

        var text = TextRules.RequiredText(reference, ReferenceMaxLength, "reference", []);
        var noteText = TextRules.OptionalText(note, NoteMaxLength, "note", []);
        return errors.Count > 0
            ? Result.Failure<SubscriptionClaim>(errors)
            : new SubscriptionClaim
            {
                Kind = price.Kind,
                ApartmentCount = apartmentCount,
                PricePerApartmentMonth = price.PricePerApartmentMonth,
                Fee = price.Fee(apartmentCount),
                Amount = Money.FromRials(amount),
                PaidOn = paidOn,
                Reference = text,
                Note = noteText,
                ReceiptFileId = receiptFileId,
                RegisteredOn = today,
                RegisteredAt = now,
                RegisteredByUserId = userId,
                TicketId = ticketId,
                State = ClaimState.Submitted,
            };
    }

    public Result<bool> Accept(long administratorId, DateTimeOffset now) => Decide(ClaimState.Accepted, administratorId, now, null);

    public Result<bool> Reject(long administratorId, DateTimeOffset now, string? reason)
    {
        var errors = new List<DomainError>();
        var text = TextRules.RequiredText(reason, ReasonMaxLength, "reason", errors);
        return errors.Count > 0 ? Result.Failure<bool>(errors) : Decide(ClaimState.Rejected, administratorId, now, text);
    }

    /// <summary>The administrator asks for more information; the question goes into the ticket.</summary>
    public Result<bool> RequestInformation()
    {
        if (!IsOpen)
        {
            return new DomainError(BillingErrors.ClaimNotOpen);
        }

        State = ClaimState.NeedsInformation;
        return true;
    }

    private Result<bool> Decide(ClaimState state, long administratorId, DateTimeOffset now, string? reason)
    {
        if (!IsOpen)
        {
            return new DomainError(BillingErrors.ClaimNotOpen);
        }

        State = state;
        DecidedAt = now;
        DecidedByUserId = administratorId;
        Reason = reason;
        return true;
    }
}

/// <summary>
/// A period the administrator accepted (<c>Billing.SubscriptionPeriod</c>, R-0026 FR-5): it starts on the later of the
/// claim's start and the day after the building's current cover (trial or period), and runs for the claim's months.
/// Periods of a building never overlap, since each starts after the cover the one before it set. The operator's money,
/// never posted to the building's ledger (FR-9). Building-owned.
/// </summary>
public sealed class SubscriptionPeriod : TrackedEntity, ITenantOwned
{
    private SubscriptionPeriod()
    {
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long ClaimId { get; private set; }

    public PeriodKind Kind { get; private set; }

    public DateOnly StartsOn { get; private set; }

    public DateOnly EndsOn { get; private set; }

    public Money Fee { get; private set; }

    public Money Amount { get; private set; }

    public DateTimeOffset AcceptedAt { get; private set; }

    public long AcceptedByUserId { get; private set; }

    /// <summary>The period an accepted <paramref name="claim"/> buys, after <paramref name="coveredThrough"/>.</summary>
    public static SubscriptionPeriod For(SubscriptionClaim claim, DateOnly? coveredThrough, MonthBasis basis, long administratorId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(claim);
        var start = coveredThrough is { } covered && covered >= claim.RegisteredOn ? covered.AddDays(1) : claim.RegisteredOn;
        return new SubscriptionPeriod
        {
            ClaimId = claim.Id,
            Kind = claim.Kind,
            StartsOn = start,
            EndsOn = BillingCalendar.LastDay(basis, start, BillingCalendar.Months(claim.Kind)),
            Fee = claim.Fee,
            Amount = claim.Amount,
            AcceptedAt = now,
            AcceptedByUserId = administratorId,
        };
    }
}

public static class BillingErrors
{
    /// <summary>The building's subscription is unpaid past the grace days: it is read-only (R-0026 FR-8, AC-2; 402).</summary>
    public const string SubscriptionInactive = "billing.subscription_inactive";

    /// <summary>The administrator does not offer this period kind now (R-0026 FR-1).</summary>
    public const string PeriodNotOffered = "billing.period_not_offered";

    /// <summary>The building has an open claim already; it is answered first.</summary>
    public const string ClaimAlreadyOpen = "billing.claim_already_open";

    /// <summary>The claim was accepted or rejected already.</summary>
    public const string ClaimNotOpen = "billing.claim_not_open";

    /// <summary>The month basis is chosen once, when the installation is set up.</summary>
    public const string MonthBasisFixed = "billing.month_basis_fixed";
}
