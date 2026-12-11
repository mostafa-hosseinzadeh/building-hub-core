using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Tests.Common;

public sealed class DateRangeTests
{
    private static readonly DateRange Farvardin1404 = new(new DateOnly(2025, 3, 21), new DateOnly(2025, 4, 20));

    [Fact]
    public void Days_counts_both_ends() => Assert.Equal(31, Farvardin1404.Days);

    [Fact]
    public void Single_day_range_has_one_day() =>
        Assert.Equal(1, new DateRange(new DateOnly(2025, 3, 21), new DateOnly(2025, 3, 21)).Days);

    [Fact]
    public void End_before_start_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new DateRange(new DateOnly(2025, 3, 21), new DateOnly(2025, 3, 20)));

    [Fact]
    public void Contains_includes_both_ends()
    {
        Assert.True(Farvardin1404.Contains(new DateOnly(2025, 3, 21)));
        Assert.True(Farvardin1404.Contains(new DateOnly(2025, 4, 20)));
        Assert.False(Farvardin1404.Contains(new DateOnly(2025, 4, 21)));
    }

    [Fact]
    public void Intersect_returns_shared_days_or_null()
    {
        var other = new DateRange(new DateOnly(2025, 4, 10), new DateOnly(2025, 5, 10));
        var touching = new DateRange(new DateOnly(2025, 4, 20), new DateOnly(2025, 4, 30));
        var apart = new DateRange(new DateOnly(2025, 4, 21), new DateOnly(2025, 4, 30));

        Assert.Equal(new DateRange(new DateOnly(2025, 4, 10), new DateOnly(2025, 4, 20)), Farvardin1404.Intersect(other));
        Assert.Equal(1, Farvardin1404.Intersect(touching)?.Days);
        Assert.Null(Farvardin1404.Intersect(apart));
        Assert.False(Farvardin1404.Overlaps(apart));
    }
}
