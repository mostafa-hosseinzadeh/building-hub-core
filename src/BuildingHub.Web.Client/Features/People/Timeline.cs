using System.Globalization;
using BuildingHub.Contracts.Access;
using BuildingHub.Domain.Calendar;
using BuildingHub.Web.Client.Session;

namespace BuildingHub.Web.Client.Features.People;

/// <summary>One bar on a timeline lane: where it starts and how wide it is, in percent of the range.</summary>
public sealed record TimelineBar(double Start, double Width, string Label, bool Vacant, bool Open, string Title);

/// <summary>A year mark on the timeline's axis.</summary>
public sealed record TimelineYear(double Start, double Width, string Label);

/// <summary>
/// The date range a timeline shows, whole years in the user's calendar, and the arithmetic that places dated periods in
/// it (R-0002 FR-2 to FR-6; prototypes/m1/apartment.html). Inline-start offsets follow the page direction, so the same
/// numbers draw right to left in Persian.
/// </summary>
public sealed class Timeline
{
    /// <summary>The longest range the occupancy API answers (Occupancy.MaxDays, about ten years).</summary>
    public const int MaxDays = 3650;

    private Timeline(DateOnly from, DateOnly to)
    {
        From = from;
        To = to;
    }

    public DateOnly From { get; }

    public DateOnly To { get; }

    public int Days => To.DayNumber - From.DayNumber + 1;

    private static bool Jalali => DisplayOptions.Current.Calendar == CalendarSystem.Jalali;

    /// <summary>Whole calendar years from the earliest start to the later of today and the latest end.</summary>
    public static Timeline Covering(IEnumerable<DateOnly> starts, IEnumerable<DateOnly> ends, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(starts);
        ArgumentNullException.ThrowIfNull(ends);
        var first = starts.DefaultIfEmpty(today).Min();
        var last = ends.Append(today).Max();
        var from = YearStart(YearOf(first));
        var to = YearEnd(YearOf(last));
        while (to.DayNumber - from.DayNumber + 1 > MaxDays && YearOf(from) < YearOf(to))
        {
            from = YearStart(YearOf(from) + 1);
        }

        return new(from, to);
    }

    /// <summary>The calendar year that contains <paramref name="date"/>.</summary>
    public static Timeline Year(DateOnly date) => new(YearStart(YearOf(date)), YearEnd(YearOf(date)));

    public IReadOnlyList<TimelineYear> Years()
    {
        var years = new List<TimelineYear>();
        for (var year = YearOf(From); year <= YearOf(To); year++)
        {
            var (start, width) = Place(YearStart(year), YearEnd(year));
            years.Add(new(start, width, year.ToString(CultureInfo.InvariantCulture)));
        }

        return years;
    }

    /// <summary>A bar for a period, or none when it lies outside the range. An open end runs to the range's end.</summary>
    public TimelineBar? Bar(DateOnly from, DateOnly? to, string label, string title, bool vacant = false)
    {
        var end = to ?? To;
        if (end < From || from > To)
        {
            return null;
        }

        var (start, width) = Place(from, end);
        return new(start, width, label, vacant, to is null, title);
    }

    private (double Start, double Width) Place(DateOnly from, DateOnly to)
    {
        var first = Math.Max(from.DayNumber, From.DayNumber);
        var last = Math.Min(to.DayNumber, To.DayNumber);
        var start = 100.0 * (first - From.DayNumber) / Days;
        var width = 100.0 * (last - first + 1) / Days;
        return (Math.Round(start, 3), Math.Round(width, 3));
    }

    private static int YearOf(DateOnly date) =>
        Jalali && SolarHijriCalendar.TryFromGregorian(date, out var solar) ? solar.Year : date.Year;

    private static DateOnly YearStart(int year) =>
        Jalali && SolarHijriCalendar.IsSupported(year) ? SolarHijriCalendar.FirstDayOfYear(year) : new DateOnly(year, 1, 1);

    private static DateOnly YearEnd(int year) =>
        Jalali && SolarHijriCalendar.IsSupported(year) ? SolarHijriCalendar.LastDayOfYear(year) : new DateOnly(year, 12, 31);
}

/// <summary>A named row of bars, such as ownership or headcount.</summary>
public sealed record TimelineLane(string Name, IReadOnlyList<TimelineBar> Bars);
