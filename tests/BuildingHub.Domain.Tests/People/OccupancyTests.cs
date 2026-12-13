using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;

namespace BuildingHub.Domain.Tests.People;

public sealed class OccupancyTests
{
    private static readonly DateOnly Day1 = new(2025, 3, 21);

    [Fact]
    public void Days_without_a_residency_are_vacant()
    {
        var residency = Tenure.CreateResidency(1, Day1.AddDays(10), Day1.AddDays(19), null).Value;

        var segments = OccupancyCalculator.Segments(new DateRange(Day1, Day1.AddDays(29)), [residency], [], []);

        Assert.Equal(
            [(Day1, Day1.AddDays(9), true), (Day1.AddDays(10), Day1.AddDays(19), false), (Day1.AddDays(20), Day1.AddDays(29), true)],
            segments.Select(s => (s.Days.Start, s.Days.End, s.IsVacant)));
    }

    [Fact]
    public void An_explicit_vacancy_period_makes_days_of_a_residency_vacant()
    {
        var residency = Tenure.CreateResidency(1, Day1, null, null).Value;
        var vacancy = VacancyPeriod.Create(1, Day1.AddDays(5), Day1.AddDays(6), "away").Value;

        var segments = OccupancyCalculator.Segments(new DateRange(Day1, Day1.AddDays(9)), [residency], [vacancy], []);

        Assert.Equal([false, true, false], segments.Select(s => s.IsVacant));
        Assert.Equal(new DateRange(Day1.AddDays(5), Day1.AddDays(6)), segments[1].Days);
    }

    [Fact]
    [Trait("AC", "R-0002.AC-5")]
    public void A_headcount_of_zero_is_valid_and_kept_apart_from_an_unrecorded_headcount()
    {
        var residency = Tenure.CreateResidency(1, Day1, null, null).Value;
        var zero = Headcount.Create(1, Day1, Day1.AddDays(4), 0).Value;
        var three = Headcount.Create(1, Day1.AddDays(5), Day1.AddDays(7), 3).Value;

        var segments = OccupancyCalculator.Segments(new DateRange(Day1, Day1.AddDays(9)), [residency], [], [zero, three]);

        Assert.Equal([0, 3, (int?)null], segments.Select(s => s.Headcount));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void A_headcount_outside_0_to_100_is_refused(int count) =>
        Assert.Contains(Headcount.Create(1, Day1, null, count).Errors, e => e.Field == "count" && e.Code == "validation.out_of_range");

    [Fact]
    public void Open_ended_periods_overlap_everything_after_their_start()
    {
        Assert.True(DatedPeriod.Overlaps(Day1, null, Day1.AddYears(5), Day1.AddYears(6)));
        Assert.False(DatedPeriod.Overlaps(Day1, Day1.AddDays(1), Day1.AddDays(2), null));
        Assert.True(DatedPeriod.Overlaps(Day1, Day1.AddDays(2), Day1.AddDays(2), null));
    }
}
