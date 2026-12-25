using System.Globalization;
using BuildingHub.Domain.Calendar;
using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Ledger;

public enum FiscalYearStatus
{
    Open,
    Closed,
}

/// <summary>A fiscal year of the building (<c>Ledger.FiscalYear</c>, R-0007 FR-5 to FR-7): the boundary of entry
/// numbers and of closing. By default 1 Farvardin to the last day of Esfand of the official calendar. The first one is
/// the initial period, from the start day of the books on (R-0032 FR-2). Years never overlap and follow each other
/// without a hole.</summary>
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

    /// <summary>The year's name in the Solar Hijri calendar: <c>1405</c>, or <c>1406-1407</c> when it spans two.</summary>
    public string Label => LabelOf(new DateRange(StartDate, EndDate));

    public static string LabelOf(DateRange period)
    {
        var (first, last) = (SolarHijriCalendar.FromGregorian(period.Start).Year, SolarHijriCalendar.FromGregorian(period.End).Year);
        return first == last ? first.ToString(CultureInfo.InvariantCulture) : string.Create(CultureInfo.InvariantCulture, $"{first}-{last}");
    }

    /// <summary>True for a period shorter than the year that starts on its first day: a gap-filler period (R-0007 FR-5), or an
    /// initial period that starts within a year.</summary>
    public static bool IsGap(DateRange period)
    {
        var start = StartOf(period.Start);
        return period.End < Containing(period.Start, start.Month, start.Day).End;
    }

    /// <summary>The month and day a year starts on when it starts on <paramref name="firstDay"/>.</summary>
    public static (int Month, int Day) StartOf(DateOnly firstDay)
    {
        var day = SolarHijriCalendar.FromGregorian(firstDay);
        return (day.Month, day.Day);
    }

    /// <summary>The period after one that ended on <paramref name="previousEnd"/>, when years start on the given
    /// month and day: a full year, or the gap-filler period up to the next such day (R-0007 FR-5).</summary>
    public static DateRange PeriodAfter(DateOnly previousEnd, int startMonth, int startDay)
    {
        var first = previousEnd.AddDays(1);
        return new DateRange(first, Containing(first, startMonth, startDay).End);
    }

    /// <summary>Opens the period <see cref="PeriodAfter"/> gives.</summary>
    public static FiscalYear OpenAfter(DateOnly previousEnd, int startMonth, int startDay)
    {
        var period = PeriodAfter(previousEnd, startMonth, startDay);
        return new FiscalYear { StartDate = period.Start, EndDate = period.End };
    }

    /// <summary>Closes the year once its closing entries are posted (R-0007 FR-7).</summary>
    public void Close(DateTimeOffset now, long userId)
    {
        if (Status == FiscalYearStatus.Closed)
        {
            throw new InvalidOperationException("The year is closed already.");
        }

        (Status, ClosedAt, ClosedByUserId) = (FiscalYearStatus.Closed, now, userId);
    }

    /// <summary>Opens a closed year again; its closing entries are reversed next.</summary>
    public void Reopen()
    {
        if (Status == FiscalYearStatus.Open)
        {
            throw new InvalidOperationException("The year is open already.");
        }

        (Status, ClosedAt, ClosedByUserId) = (FiscalYearStatus.Open, null, null);
    }

    /// <summary>Opens the initial period (R-0032 FR-2): from <paramref name="firstDay"/> to the end of the year that contains
    /// it, when years start on day <paramref name="startDay"/> of Solar Hijri month <paramref name="startMonth"/>.</summary>
    public static FiscalYear OpenFirst(DateOnly firstDay, int startMonth, int startDay)
    {
        var year = new FiscalYear();
        year.StartOn(firstDay, startMonth, startDay);
        return year;
    }

    /// <summary>Moves the initial period while the books have not started, so nothing is posted in it.</summary>
    public void StartOn(DateOnly firstDay, int startMonth, int startDay) =>
        (StartDate, EndDate) = (firstDay, Containing(firstDay, startMonth, startDay).End);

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
