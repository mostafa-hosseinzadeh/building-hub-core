using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Billing;

/// <summary>
/// The installation's subscription settings (<c>Billing.BillingSettings</c>, R-0026 FR-1b, FR-2, FR-3, FR-7), set by
/// the administrator: whether buildings must subscribe, the trial and grace lengths, and the "free below X apartments"
/// limit. The month basis of periods is chosen once when the installation is set up (owner's decision at the start of
/// step T.5). One row, created by the migration. Central.
/// </summary>
public sealed class BillingSettings : TrackedEntity
{
    public const int DefaultTrialDays = 30;
    public const int MaxTrialDays = 366;
    public const int DefaultGraceDays = 7;
    public const int MaxGraceDays = 90;
    public const int MaxFreeBelow = 100_000;
    public const int MaxAccountHolderLength = 100;

    private BillingSettings()
    {
    }

    /// <summary>Whether buildings need a subscription unless the administrator says otherwise for one building
    /// (FR-2). Off until the administrator turns it on, so an installation that charges nobody never locks a
    /// building.</summary>
    public bool SubscriptionRequired { get; private set; }

    /// <summary>The trial length of new buildings, in days (FR-3).</summary>
    public int TrialDays { get; private set; } = DefaultTrialDays;

    /// <summary>The days after the end of the trial or the last period before the building turns read-only (FR-7).</summary>
    public int GraceDays { get; private set; } = DefaultGraceDays;

    /// <summary>Buildings with fewer active apartments than this need no subscription (FR-1b); null for off.</summary>
    public int? FreeBelowApartments { get; private set; }

    /// <summary>The operator's IBAN that managers pay the subscription into, shown on their subscription page (owner's
    /// decision, 2026-12-20); null until the administrator sets it.</summary>
    public string? DepositIban { get; private set; }

    /// <summary>The name the deposit account is held in; set together with <see cref="DepositIban"/>.</summary>
    public string? DepositAccountHolder { get; private set; }

    public MonthBasis MonthBasis { get; private set; }

    /// <summary>When the month basis was chosen; null until the installation is set up.</summary>
    public DateTimeOffset? MonthBasisSetAt { get; private set; }

    /// <summary>Settings with the defaults, as the migration creates them.</summary>
    public static BillingSettings Create() => new();

    /// <summary>Chooses the month basis, once (owner's decision at the start of step T.5).</summary>
    public Result<bool> ChooseMonthBasis(MonthBasis basis, DateTimeOffset now)
    {
        if (!Enum.IsDefined(basis))
        {
            return new DomainError(TextRules.InvalidFormat, "monthBasis");
        }

        if (MonthBasisSetAt is not null)
        {
            return new DomainError(BillingErrors.MonthBasisFixed);
        }

        MonthBasis = basis;
        MonthBasisSetAt = now;
        return true;
    }

    public Result<BillingSettings> Update(
        bool subscriptionRequired, int trialDays, int graceDays, int? freeBelowApartments, string? depositIban, string? depositAccountHolder)
    {
        var errors = new List<DomainError>();
        var holder = TextRules.OptionalText(depositAccountHolder, MaxAccountHolderLength, "depositAccountHolder", errors);
        string? iban = null;
        if (!string.IsNullOrWhiteSpace(depositIban))
        {
            iban = Iban.Normalize(depositIban);
            if (iban is null)
            {
                errors.Add(new DomainError(TextRules.InvalidFormat, "depositIban"));
            }
            else if (holder is null)
            {
                errors.Add(new DomainError(TextRules.Required, "depositAccountHolder"));
            }
        }
        else if (holder is not null)
        {
            errors.Add(new DomainError(TextRules.Required, "depositIban"));
        }

        if (trialDays is < 0 or > MaxTrialDays)
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "trialDays"));
        }

        if (graceDays is < 0 or > MaxGraceDays)
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "graceDays"));
        }

        if (freeBelowApartments is < 1 or > MaxFreeBelow)
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "freeBelowApartments"));
        }

        if (errors.Count > 0)
        {
            return Result.Failure<BillingSettings>(errors);
        }

        SubscriptionRequired = subscriptionRequired;
        TrialDays = trialDays;
        GraceDays = graceDays;
        FreeBelowApartments = freeBelowApartments;
        DepositIban = iban;
        DepositAccountHolder = iban is null ? null : holder;
        return this;
    }
}

/// <summary>
/// The price of one period kind from a day on (<c>Billing.SubscriptionPrice</c>, R-0026 FR-1): whole rials per active
/// apartment per month, so a longer period can be cheaper per month; a kind may be offered or not. A change applies to
/// periods that start after the day it was made: it takes effect the next day, and the rows before stay as the history.
/// Central.
/// </summary>
public sealed class SubscriptionPrice : TrackedEntity
{
    /// <summary>A bound that keeps fees far from overflowing <see cref="long"/>.</summary>
    public const long MaxPricePerApartmentMonth = 1_000_000_000_000;

    private SubscriptionPrice()
    {
    }

    public PeriodKind Kind { get; private set; }

    /// <summary>Whole rials per active apartment per month of the period.</summary>
    public Money PricePerApartmentMonth { get; private set; }

    /// <summary>Whether managers may claim this kind of period.</summary>
    public bool Offered { get; private set; }

    /// <summary>The first day periods starting on it use this price.</summary>
    public DateOnly EffectiveFrom { get; private set; }

    public long SetByUserId { get; private set; }

    public static Result<SubscriptionPrice> Set(PeriodKind kind, long pricePerApartmentMonth, bool offered, DateOnly effectiveFrom, long userId)
    {
        var errors = Check(kind, pricePerApartmentMonth, offered);
        return errors.Count > 0
            ? Result.Failure<SubscriptionPrice>(errors)
            : new SubscriptionPrice
            {
                Kind = kind,
                PricePerApartmentMonth = Money.FromRials(pricePerApartmentMonth),
                Offered = offered,
                EffectiveFrom = effectiveFrom,
                SetByUserId = userId,
            };
    }

    /// <summary>A second change on the same day replaces the first, which never applied to any period.</summary>
    public Result<SubscriptionPrice> Change(long pricePerApartmentMonth, bool offered, long userId)
    {
        var errors = Check(Kind, pricePerApartmentMonth, offered);
        if (errors.Count > 0)
        {
            return Result.Failure<SubscriptionPrice>(errors);
        }

        PricePerApartmentMonth = Money.FromRials(pricePerApartmentMonth);
        Offered = offered;
        SetByUserId = userId;
        return this;
    }

    /// <summary>The fee of one period for <paramref name="apartments"/> active apartments (FR-1, AC-2b).</summary>
    public Money Fee(int apartments) => PricePerApartmentMonth.Multiply(apartments).Multiply(BillingCalendar.Months(Kind));

    private static List<DomainError> Check(PeriodKind kind, long price, bool offered)
    {
        var errors = new List<DomainError>();
        if (!Enum.IsDefined(kind))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "kind"));
        }

        if (price < 0 || price > MaxPricePerApartmentMonth || (offered && price == 0))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "pricePerApartmentMonth"));
        }

        return errors;
    }
}
