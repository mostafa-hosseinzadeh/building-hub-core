using System.Globalization;
using BuildingHub.Domain.Calendar;

namespace BuildingHub.Domain.Tests.Calendar;

/// <summary>The checks listed in docs/reference/solar-hijri-calendar.md, section "Tests".</summary>
public sealed class SolarHijriCalendarTests
{
    private static readonly string TablePath = Path.Combine(AppContext.BaseDirectory, "Calendar", "SolarHijriYears.csv");

    private static IEnumerable<string[]> Rows() =>
        File.ReadAllLines(TablePath).Skip(1).Where(l => l.Length > 0).Select(l => l.Split(','));

    [Fact]
    public void Table_has_293_consecutive_years_from_1206_to_1498()
    {
        var years = Rows().Select(r => int.Parse(r[0], CultureInfo.InvariantCulture)).ToList();

        Assert.Equal(293, years.Count);
        Assert.Equal(Enumerable.Range(1206, 293), years);
    }

    [Fact]
    public void Year_lengths_match_the_official_leap_markers()
    {
        foreach (var row in Rows())
        {
            var year = int.Parse(row[0], CultureInfo.InvariantCulture);
            var markedLeap = row[1].Length > 0;

            Assert.Equal(markedLeap, SolarHijriCalendar.IsLeapYear(year));
            Assert.Equal(markedLeap ? 366 : 365, SolarHijriCalendar.DaysInYear(year));
        }
    }

    [Fact]
    public void First_day_follows_the_noon_rule()
    {
        foreach (var row in Rows())
        {
            var firstDay = DateOnly.ParseExact(row[2], "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var equinoxDate = DateOnly.ParseExact(row[3], "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var equinoxTime = TimeOnly.ParseExact(row[4], "HH:mm", CultureInfo.InvariantCulture);
            var expected = equinoxTime < new TimeOnly(12, 0) ? equinoxDate : equinoxDate.AddDays(1);

            Assert.True(expected == firstDay, $"Year {row[0]}: expected 1 Farvardin {expected:yyyy-MM-dd}, table has {firstDay:yyyy-MM-dd}.");
            Assert.Equal(firstDay, SolarHijriCalendar.FirstDayOfYear(int.Parse(row[0], CultureInfo.InvariantCulture)));
        }
    }

    [Theory]
    [InlineData(1399, 1, 1, "2020-03-20")]
    [InlineData(1400, 1, 1, "2021-03-21")]
    [InlineData(1403, 12, 30, "2025-03-20")]
    [InlineData(1404, 1, 1, "2025-03-21")]
    [InlineData(1405, 1, 1, "2026-03-21")]
    [InlineData(1405, 9, 20, "2026-12-11")]
    [InlineData(1206, 1, 1, "1827-03-22")]
    [InlineData(1498, 12, 30, "2120-03-20")]
    public void Anchor_dates_convert_both_ways(int year, int month, int day, string gregorian)
    {
        var expected = DateOnly.ParseExact(gregorian, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var solar = SolarHijriDate.Create(year, month, day);

        Assert.Equal(expected, SolarHijriCalendar.ToGregorian(solar));
        Assert.Equal(solar, SolarHijriCalendar.FromGregorian(expected));
    }

    [Fact]
    public void Every_day_in_the_supported_range_round_trips_in_order()
    {
        var previous = default(SolarHijriDate);
        for (var date = SolarHijriCalendar.MinDate; date <= SolarHijriCalendar.MaxDate; date = date.AddDays(1))
        {
            var solar = SolarHijriCalendar.FromGregorian(date);

            Assert.Equal(date, SolarHijriCalendar.ToGregorian(solar));
            if (previous != default)
            {
                Assert.True(solar > previous);
            }

            previous = solar;
        }
    }

    [Fact]
    public void Dates_outside_the_table_are_refused()
    {
        Assert.False(SolarHijriCalendar.TryFromGregorian(SolarHijriCalendar.MinDate.AddDays(-1), out _));
        Assert.False(SolarHijriCalendar.TryFromGregorian(SolarHijriCalendar.MaxDate.AddDays(1), out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => SolarHijriCalendar.FromGregorian(new DateOnly(2120, 3, 21)));
        Assert.Throws<ArgumentOutOfRangeException>(() => SolarHijriCalendar.FirstDayOfYear(1499));
    }

    [Theory]
    [InlineData(1403, 12, 30)]
    [InlineData(1404, 12, 29)]
    [InlineData(1400, 6, 31)]
    [InlineData(1400, 7, 30)]
    public void Last_days_of_months_exist(int year, int month, int day) =>
        Assert.True(SolarHijriDate.TryCreate(year, month, day, out _));

    [Theory]
    [InlineData(1404, 12, 30)]
    [InlineData(1400, 7, 31)]
    [InlineData(1400, 13, 1)]
    [InlineData(1400, 0, 1)]
    [InlineData(1205, 12, 29)]
    [InlineData(1499, 1, 1)]
    public void Invalid_dates_are_refused(int year, int month, int day) =>
        Assert.False(SolarHijriDate.TryCreate(year, month, day, out _));

    [Fact]
    public void Malformed_tables_are_rejected()
    {
        var good = File.ReadAllText(TablePath);

        Assert.Throws<FormatException>(() => SolarHijriCalendar.ParseTable(good.Replace("1400,,2021-03-21", "1400,quadrennial,2021-03-21", StringComparison.Ordinal)));
        Assert.Throws<FormatException>(() => SolarHijriCalendar.ParseTable(good.Replace("1400,,", "1401,,", StringComparison.Ordinal)));
        Assert.Throws<FormatException>(() => SolarHijriCalendar.ParseTable("Year,Leap\n"));
    }
}
