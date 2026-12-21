using BuildingHub.Domain.Calendar;
using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Ledger;

public enum FiscalYearStatus
{
    Open,
    Closed,
}

/// <summary>A fiscal year of the building (<c>Ledger.FiscalYear</c>, R-0007 FR-5 to FR-7): the boundary of entry
/// numbers and of closing. By default 1 Farvardin to the last day of Esfand of the official calendar. Years never
/// overlap and follow each other without a hole.</summary>
public sealed class FiscalYear : TrackedEntity, ITenantOwned
{
    /// <summary>The last day of a month a year may start on (R-0007 FR-5): every month of every year has it.</summary>
    public const int MaxStartDay = 29;

    private FiscalYear()
    {
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public DateOnly StartDate { get; private set; }

    /// <summary>The last day of the year, inclusive.</summary>
    public DateOnly EndDate { get; private set; }

    public FiscalYearStatus Status { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public long? ClosedByUserId { get; private set; }

    /// <summary>The year's entry numbers, starting at 1.</summary>
    public EntryNumberCounter Numbers { get; private set; } = EntryNumberCounter.Start();

    /// <summary>Opens the year that contains <paramref name="date"/>, when years start on day
    /// <paramref name="startDay"/> of Solar Hijri month <paramref name="startMonth"/>.</summary>
    public static FiscalYear OpenFor(DateOnly date, int startMonth, int startDay)
    {
        var period = Containing(date, startMonth, startDay);
        return new FiscalYear { StartDate = period.Start, EndDate = period.End };
    }

    /// <summary>The first and last day of the fiscal year that contains <paramref name="date"/>.</summary>
    public static DateRange Containing(DateOnly date, int startMonth, int startDay)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(startDay, MaxStartDay);
        var year = SolarHijriCalendar.FromGregorian(date).Year;
        if (StartIn(year) > date)
        {
            year--;
        }

        // Only a year that starts after 1 Farvardin ends in the following Solar Hijri year.
        var end = (startMonth, startDay) == (1, 1) ? SolarHijriCalendar.LastDayOfYear(year) : StartIn(year + 1).AddDays(-1);
        return new DateRange(StartIn(year), end);

        DateOnly StartIn(int solarYear) => SolarHijriCalendar.ToGregorian(SolarHijriDate.Create(solarYear, startMonth, startDay));
    }
}

/// <summary>The next free entry number of a fiscal year (<c>Ledger.EntryNumberCounter</c>, R-0007 FR-4). The database
/// row is increased in the posting transaction, which serializes the postings of a year, so numbers have no gaps.</summary>
public sealed class EntryNumberCounter : ITenantOwned
{
    private EntryNumberCounter()
    {
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long FiscalYearId { get; private set; }

    public long NextNumber { get; private set; }

    internal static EntryNumberCounter Start() => new() { NextNumber = 1 };
}
