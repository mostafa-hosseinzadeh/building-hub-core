using BuildingHub.Domain.Calendar;
using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Buildings;

/// <summary>A building's own settings (R-0001 FR-1): one row per tenant, which the database enforces (ADR 0020).</summary>
public sealed class Building : TrackedEntity, ITenantOwned
{
    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public const string DefaultTimeZone = "Asia/Tehran";
    public const int NameMaxLength = 200;
    public const int AddressMaxLength = 500;
    public const int DefaultChargeDueDays = 10;
    public const int MaxChargeDueDays = 365;

    private Building()
    {
        Name = "";
        TimeZone = DefaultTimeZone;
    }

    public string Name { get; private set; }

    public string? Address { get; private set; }

    /// <summary>IANA time zone used to turn moments into business dates.</summary>
    public string TimeZone { get; private set; }

    /// <summary>Month of the Solar Hijri year in which fiscal years not opened yet start (1 = Farvardin).</summary>
    public int FiscalYearStartMonth { get; private set; } = 1;

    public int FiscalYearStartDay { get; private set; } = 1;

    /// <summary>The start day of the books (R-0032): from it on the system is the book of record; earlier history is imported
    /// (ADR 0014).</summary>
    public DateOnly GoLiveDate { get; private set; }

    public CurrencyUnit DefaultCurrencyUnit { get; private set; }

    public DigitStyle DefaultDigits { get; private set; }

    /// <summary>Whether an expense without an attachment gives a warning (R-0012 FR-5).</summary>
    public bool WarnMissingAttachments { get; private set; } = true;

    /// <summary>The days from issuing a charge to its due date, unless the manager enters another date (R-0008).</summary>
    public int ChargeDueDays { get; private set; } = DefaultChargeDueDays;

    /// <summary>Whether the books started, with confirmed opening balances (R-0032) or with imported history (R-0015). Until
    /// then nothing is posted to the ledger.</summary>
    public bool IsLive { get; private set; }

    /// <summary>Starts the books, once: from now on <see cref="GoLiveDate"/> is fixed.</summary>
    public void StartBooks()
    {
        if (IsLive)
        {
            throw new InvalidOperationException("The books started already.");
        }

        IsLive = true;
    }

    public static Result<Building> Create(
        string? name,
        string? address,
        string? timeZone,
        DateOnly goLiveDate,
        CurrencyUnit defaultCurrencyUnit,
        DigitStyle defaultDigits)
    {
        var building = new Building();
        var errors = building.Apply(name, address, timeZone, goLiveDate, defaultCurrencyUnit, defaultDigits);
        return errors.Count == 0 ? building : Result.Failure<Building>(errors);
    }

    /// <summary>Changes the settings the administrator edits (R-0001 FR-1). The go-live date is fixed once the building
    /// is live; the fiscal-year start changes through the ledger feature (R-0007 FR-5).</summary>
    public IReadOnlyList<DomainError> ChangeSettings(
        string? name,
        string? address,
        string? timeZone,
        DateOnly goLiveDate,
        CurrencyUnit defaultCurrencyUnit,
        DigitStyle defaultDigits)
    {
        if (IsLive && goLiveDate != GoLiveDate)
        {
            return [new DomainError(BuildingErrors.AlreadyLive, "goLiveDate")];
        }

        var candidate = Create(name, address, timeZone, goLiveDate, defaultCurrencyUnit, defaultDigits);
        if (!candidate.IsSuccess)
        {
            return candidate.Errors;
        }

        Apply(name, address, timeZone, goLiveDate, defaultCurrencyUnit, defaultDigits);
        return [];
    }

    public void SetMissingAttachmentWarning(bool warn) => WarnMissingAttachments = warn;

    public IReadOnlyList<DomainError> SetChargeDueDays(int days)
    {
        if (days is < 0 or > MaxChargeDueDays)
        {
            return [new DomainError(BuildingErrors.OutOfRange, "chargeDueDays")];
        }

        ChargeDueDays = days;
        return [];
    }

    /// <summary>Changes the day later fiscal years start on (R-0007 FR-5); years opened already keep their dates.</summary>
    public IReadOnlyList<DomainError> ChangeFiscalYearStart(int month, int day)
    {
        var errors = new List<DomainError>();
        if (month is < 1 or > 12)
        {
            errors.Add(new DomainError(BuildingErrors.OutOfRange, "month"));
        }

        if (day is < 1 or > Ledger.FiscalYear.MaxStartDay)
        {
            errors.Add(new DomainError(BuildingErrors.OutOfRange, "day"));
        }

        if (errors.Count == 0)
        {
            (FiscalYearStartMonth, FiscalYearStartDay) = (month, day);
        }

        return errors;
    }

    private List<DomainError> Apply(
        string? name,
        string? address,
        string? timeZone,
        DateOnly goLiveDate,
        CurrencyUnit defaultCurrencyUnit,
        DigitStyle defaultDigits)
    {
        var errors = new List<DomainError>();
        Name = TextRules.RequiredText(name, NameMaxLength, "name", errors);
        Address = TextRules.OptionalText(address, AddressMaxLength, "address", errors);
        TimeZone = string.IsNullOrWhiteSpace(timeZone) ? DefaultTimeZone : timeZone.Trim();
        GoLiveDate = goLiveDate;
        DefaultCurrencyUnit = defaultCurrencyUnit;
        DefaultDigits = defaultDigits;

        if (!IsKnownTimeZone(TimeZone))
        {
            errors.Add(new DomainError(BuildingErrors.InvalidTimeZone, "timeZone"));
        }

        // The first fiscal year starts on the go-live date (R-0032 FR-2).
        if (!SolarHijriCalendar.IsSupported(goLiveDate))
        {
            errors.Add(new DomainError(BuildingErrors.OutOfRange, "goLiveDate"));
        }

        if (!Enum.IsDefined(defaultCurrencyUnit))
        {
            errors.Add(new DomainError(TextRules.Required, "defaultCurrencyUnit"));
        }

        if (!Enum.IsDefined(defaultDigits))
        {
            errors.Add(new DomainError(TextRules.Required, "defaultDigits"));
        }

        return errors;
    }

    /// <summary>The business date of <paramref name="moment"/> in the building's time zone.</summary>
    public DateOnly DateOf(DateTimeOffset moment) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, TimeZoneInfo.FindSystemTimeZoneById(TimeZone)).DateTime);

    private static bool IsKnownTimeZone(string id) =>
        id.Contains('/', StringComparison.Ordinal) && TimeZoneInfo.TryFindSystemTimeZoneById(id, out _);
}
