using BuildingHub.Domain.Calendar;
using BuildingHub.Domain.Ledger;

namespace BuildingHub.Domain.Tests.Ledger;

/// <summary>The boundaries of fiscal years by the official calendar (R-0007 FR-5, AC-3).</summary>
public sealed class FiscalYearTests
{
    [Theory]
    [Trait("AC", "R-0007.AC-3")]
    [InlineData(1403, 30)]
    [InlineData(1404, 29)]
    public void A_year_runs_from_1_Farvardin_to_the_last_day_of_Esfand(int solarYear, int lastDay)
    {
        foreach (var day in new[] { Jalali(solarYear, 1, 1), Jalali(solarYear, 7, 15), Jalali(solarYear, 12, lastDay) })
        {
            var year = FiscalYear.OpenFor(day, 1, 1);

            Assert.Equal((Jalali(solarYear, 1, 1), Jalali(solarYear, 12, lastDay)), (year.StartDate, year.EndDate));
            Assert.Equal((FiscalYearStatus.Open, 1L), (year.Status, year.Numbers.NextNumber));
        }
    }

    [Fact]
    public void A_year_that_starts_later_ends_the_day_before_it_starts_again()
    {
        // 1 Mehr; the year contains the end of Esfand 1403, a leap year.
        var expected = (Jalali(1403, 7, 1), Jalali(1404, 6, 31));

        var first = FiscalYear.Containing(Jalali(1403, 7, 1), 7, 1);
        var last = FiscalYear.Containing(Jalali(1404, 6, 31), 7, 1);
        var before = FiscalYear.Containing(Jalali(1403, 6, 31), 7, 1);

        Assert.Equal(expected, (first.Start, first.End));
        Assert.Equal(first, last);
        Assert.Equal(first.Start.AddDays(-1), before.End);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(7, 1)]
    [InlineData(12, 29)]
    public void Years_follow_each_other_without_a_hole(int startMonth, int startDay)
    {
        var year = FiscalYear.Containing(Jalali(1390, 1, 1), startMonth, startDay);
        for (var i = 0; i < 40; i++)
        {
            var next = FiscalYear.Containing(year.End.AddDays(1), startMonth, startDay);
            Assert.Equal(year.End.AddDays(1), next.Start);
            Assert.InRange(next.Days, 365, 366);
            year = next;
        }
    }

    [Fact]
    public void The_last_year_of_the_official_table_has_its_end() =>
        Assert.Equal(SolarHijriCalendar.MaxDate, FiscalYear.Containing(SolarHijriCalendar.MaxDate, 1, 1).End);

    private static DateOnly Jalali(int year, int month, int day) => SolarHijriCalendar.ToGregorian(SolarHijriDate.Create(year, month, day));
}
