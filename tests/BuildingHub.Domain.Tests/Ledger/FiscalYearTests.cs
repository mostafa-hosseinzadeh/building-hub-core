using BuildingHub.Domain.Calendar;
using BuildingHub.Domain.Common;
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
            var year = FiscalYear.Containing(day, 1, 1);

            Assert.Equal((Jalali(solarYear, 1, 1), Jalali(solarYear, 12, lastDay)), (year.Start, year.End));
        }
    }

    [Fact]
    [Trait("AC", "R-0032.AC-3")]
    public void The_initial_period_runs_from_the_start_day_to_the_end_of_that_year()
    {
        var first = FiscalYear.OpenFirst(Jalali(1405, 7, 15), 1, 1);
        var next = FiscalYear.OpenAfter(first.EndDate, 1, 1);

        Assert.Equal((Jalali(1405, 7, 15), Jalali(1405, 12, 29), "1405"), (first.StartDate, first.EndDate, first.Label));
        Assert.Equal((FiscalYearStatus.Open, 1L), (first.Status, first.Numbers.NextNumber));
        Assert.Equal((Jalali(1406, 1, 1), Jalali(1406, 12, 29)), (next.StartDate, next.EndDate));

        // Years from 1 Mehr on: it ends on the last day of Shahrivar, and moves with the start day.
        first.StartOn(Jalali(1405, 2, 1), 7, 1);
        Assert.Equal((Jalali(1405, 2, 1), Jalali(1405, 6, 31)), (first.StartDate, first.EndDate));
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

    [Fact]
    public void A_changed_start_day_makes_a_gap_filler_period_up_to_the_first_new_start()
    {
        var gap = FiscalYear.OpenAfter(Jalali(1405, 12, 29), 7, 1);
        var next = FiscalYear.OpenAfter(gap.EndDate, 7, 1);

        Assert.Equal((Jalali(1406, 1, 1), Jalali(1406, 6, 31), "1406"), (gap.StartDate, gap.EndDate, gap.Label));
        Assert.Equal((Jalali(1406, 7, 1), Jalali(1407, 6, 31), "1406-1407"), (next.StartDate, next.EndDate, next.Label));
        Assert.True(FiscalYear.IsGap(new DateRange(gap.StartDate, gap.EndDate)));
        Assert.False(FiscalYear.IsGap(new DateRange(next.StartDate, next.EndDate)));
        Assert.False(FiscalYear.IsGap(new DateRange(Jalali(1403, 1, 1), Jalali(1403, 12, 30))));
    }

    [Fact]
    public void Without_a_change_the_next_period_is_a_full_year() =>
        Assert.Equal(
            FiscalYear.Containing(Jalali(1404, 1, 1), 1, 1),
            FiscalYear.PeriodAfter(Jalali(1403, 12, 30), 1, 1));

    private static DateOnly Jalali(int year, int month, int day) => SolarHijriCalendar.ToGregorian(SolarHijriDate.Create(year, month, day));
}
