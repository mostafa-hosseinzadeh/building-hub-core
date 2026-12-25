using System.Globalization;

namespace BuildingHub.Domain.Calendar;

/// <summary>
/// Converts between Gregorian dates and the Solar Hijri calendar using the official table of the
/// University of Tehran Calendar Center (ADR 0009, docs/reference/solar-hijri-calendar.md).
/// The table, not an arithmetic rule, decides the first day and length of each year.
/// </summary>
public static class SolarHijriCalendar
{
    public const int MinYear = 1206;
    public const int MaxYear = 1498;

    private const string ResourceName = "BuildingHub.Domain.Calendar.SolarHijriYears.csv";

    // Index i holds year MinYear + i. FirstDays has one extra entry: the day after the last supported day.
    private static readonly DateOnly[] FirstDays = LoadFirstDays();

    /// <summary>1 Farvardin 1206 (1827-03-22).</summary>
    public static DateOnly MinDate => FirstDays[0];

    /// <summary>The last day of Esfand 1498 (2120-03-20).</summary>
    public static DateOnly MaxDate => FirstDays[^1].AddDays(-1);

    public static bool IsSupported(int year) => year is >= MinYear and <= MaxYear;

    public static bool IsSupported(DateOnly date) => date >= MinDate && date <= MaxDate;

    public static bool IsLeapYear(int year) => DaysInYear(year) == 366;

    public static int DaysInYear(int year)
    {
        var index = IndexOf(year);
        return FirstDays[index + 1].DayNumber - FirstDays[index].DayNumber;
    }

    public static int DaysInMonth(int year, int month)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(month, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(month, 12);
        return month switch
        {
            <= 6 => 31,
            <= 11 => 30,
            _ => IsLeapYear(year) ? 30 : 29,
        };
    }

    /// <summary>The Gregorian date of 1 Farvardin of <paramref name="year"/>.</summary>
    public static DateOnly FirstDayOfYear(int year) => FirstDays[IndexOf(year)];

    /// <summary>The Gregorian date of the last day of Esfand of <paramref name="year"/> (29 or 30 Esfand).</summary>
    public static DateOnly LastDayOfYear(int year) => FirstDays[IndexOf(year) + 1].AddDays(-1);

    /// <summary>The first and last day of the Solar Hijri month that <paramref name="date"/> lies in.</summary>
    public static (DateOnly First, DateOnly Last) MonthOf(DateOnly date)
    {
        var day = FromGregorian(date);
        var first = date.AddDays(1 - day.Day);
        return (first, first.AddDays(DaysInMonth(day.Year, day.Month) - 1));
    }

    public static DateOnly ToGregorian(SolarHijriDate date)
    {
        if (date == default)
        {
            throw new ArgumentException("The Solar Hijri date is not initialised.", nameof(date));
        }

        var dayOfYear = date.Month <= 7
            ? ((date.Month - 1) * 31) + date.Day
            : 186 + ((date.Month - 7) * 30) + date.Day;
        return FirstDayOfYear(date.Year).AddDays(dayOfYear - 1);
    }

    /// <exception cref="ArgumentOutOfRangeException">The date is outside <see cref="MinDate"/> to <see cref="MaxDate"/>.</exception>
    public static SolarHijriDate FromGregorian(DateOnly date)
    {
        if (!TryFromGregorian(date, out var result))
        {
            throw new ArgumentOutOfRangeException(
                nameof(date),
                date,
                $"Dates must be between {MinDate:yyyy-MM-dd} and {MaxDate:yyyy-MM-dd} (calendar.out_of_range).");
        }

        return result;
    }

    public static bool TryFromGregorian(DateOnly date, out SolarHijriDate result)
    {
        result = default;
        if (!IsSupported(date))
        {
            return false;
        }

        // The last first day that is on or before the date.
        var search = Array.BinarySearch(FirstDays, date);
        var index = search >= 0 ? search : ~search - 1;
        var year = MinYear + index;
        var dayOfYear = date.DayNumber - FirstDays[index].DayNumber + 1;

        int month, day;
        if (dayOfYear <= 186)
        {
            month = ((dayOfYear - 1) / 31) + 1;
            day = ((dayOfYear - 1) % 31) + 1;
        }
        else
        {
            month = ((dayOfYear - 187) / 30) + 7;
            day = ((dayOfYear - 187) % 30) + 1;
        }

        result = SolarHijriDate.Create(year, month, day);
        return true;
    }

    private static int IndexOf(int year)
    {
        if (!IsSupported(year))
        {
            throw new ArgumentOutOfRangeException(nameof(year), year, $"Supported Solar Hijri years are {MinYear}-{MaxYear} (calendar.out_of_range).");
        }

        return year - MinYear;
    }

    private static DateOnly[] LoadFirstDays()
    {
        using var stream = typeof(SolarHijriCalendar).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        using var reader = new StreamReader(stream);
        return ParseTable(reader.ReadToEnd());
    }

    /// <summary>Parses and checks the table; any inconsistency is a build-breaking data error, so it throws.</summary>
    internal static DateOnly[] ParseTable(string csv)
    {
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0 || lines[0] != "Year,Leap,FirstDay,EquinoxDate,EquinoxTime")
        {
            throw new FormatException("Unexpected header in the Solar Hijri table.");
        }

        const int count = MaxYear - MinYear + 1;
        if (lines.Length - 1 != count)
        {
            throw new FormatException($"The Solar Hijri table must have {count} rows, found {lines.Length - 1}.");
        }

        var firstDays = new DateOnly[count + 1];
        var leap = new bool[count];
        for (var i = 0; i < count; i++)
        {
            var fields = lines[i + 1].Split(',');
            if (fields.Length != 5
                || int.Parse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture) != MinYear + i)
            {
                throw new FormatException($"Row {i + 2} of the Solar Hijri table is malformed or out of order.");
            }

            leap[i] = fields[1] switch
            {
                "" => false,
                "quadrennial" or "quinquennial" => true,
                _ => throw new FormatException($"Unknown leap marker '{fields[1]}' for year {fields[0]}."),
            };
            firstDays[i] = DateOnly.ParseExact(fields[2], "yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        firstDays[count] = firstDays[count - 1].AddDays(leap[count - 1] ? 366 : 365);
        for (var i = 0; i < count - 1; i++)
        {
            var length = firstDays[i + 1].DayNumber - firstDays[i].DayNumber;
            if (length != (leap[i] ? 366 : 365))
            {
                throw new FormatException($"Year {MinYear + i} has {length} days but its leap marker says otherwise.");
            }
        }

        return firstDays;
    }
}
