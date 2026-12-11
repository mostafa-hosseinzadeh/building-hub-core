using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace BuildingHub.Domain.Calendar;

/// <summary>
/// A date in the Solar Hijri (Jalali) calendar. Dates are stored as Gregorian <see cref="DateOnly"/>;
/// this type exists only for conversion, input and display through <see cref="SolarHijriCalendar"/>.
/// </summary>
public readonly record struct SolarHijriDate : IComparable<SolarHijriDate>
{
    private SolarHijriDate(int year, int month, int day)
    {
        Year = year;
        Month = month;
        Day = day;
    }

    public int Year { get; }

    public int Month { get; }

    public int Day { get; }

    /// <summary>Creates a date after checking it exists in the official table.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The date does not exist or is outside the supported years.</exception>
    public static SolarHijriDate Create(int year, int month, int day)
    {
        if (!TryCreate(year, month, day, out var date))
        {
            throw new ArgumentOutOfRangeException(
                nameof(day),
                $"{year:D4}/{month:D2}/{day:D2} is not a valid Solar Hijri date in the supported range {SolarHijriCalendar.MinYear}-{SolarHijriCalendar.MaxYear}.");
        }

        return date;
    }

    public static bool TryCreate(int year, int month, int day, out SolarHijriDate date)
    {
        if (year < SolarHijriCalendar.MinYear || year > SolarHijriCalendar.MaxYear
            || month < 1 || month > 12
            || day < 1 || day > SolarHijriCalendar.DaysInMonth(year, month))
        {
            date = default;
            return false;
        }

        date = new SolarHijriDate(year, month, day);
        return true;
    }

    /// <summary>
    /// Parses <c>yyyy/MM/dd</c> (also <c>yyyy-MM-dd</c>, and one-digit month or day). Persian and Arabic-Indic digits are accepted.
    /// </summary>
    public static bool TryParse([NotNullWhen(true)] string? text, out SolarHijriDate date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = Digits.ToWestern(text.Trim()).Split('/', '-');
        return parts.Length == 3
            && parts[0].Length == 4
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var year)
            && parts[1].Length is 1 or 2
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var month)
            && parts[2].Length is 1 or 2
            && int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var day)
            && TryCreate(year, month, day, out date);
    }

    public int CompareTo(SolarHijriDate other) =>
        (Year, Month, Day).CompareTo((other.Year, other.Month, other.Day));

    public static bool operator <(SolarHijriDate left, SolarHijriDate right) => left.CompareTo(right) < 0;

    public static bool operator >(SolarHijriDate left, SolarHijriDate right) => left.CompareTo(right) > 0;

    public static bool operator <=(SolarHijriDate left, SolarHijriDate right) => left.CompareTo(right) <= 0;

    public static bool operator >=(SolarHijriDate left, SolarHijriDate right) => left.CompareTo(right) >= 0;

    /// <summary><c>yyyy/MM/dd</c> with Western digits; the client localizes digits for display.</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Year:D4}/{Month:D2}/{Day:D2}");
}
