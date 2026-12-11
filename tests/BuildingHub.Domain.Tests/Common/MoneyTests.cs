using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Tests.Common;

public sealed class MoneyTests
{
    [Fact]
    public void Arithmetic_works_in_whole_rials()
    {
        var a = Money.FromRials(1_250_000);
        var b = Money.FromRials(250_000);

        Assert.Equal(Money.FromRials(1_500_000), a + b);
        Assert.Equal(Money.FromRials(1_000_000), a - b);
        Assert.Equal(Money.FromRials(-250_000), -b);
        Assert.Equal(Money.FromRials(3_750_000), a.Multiply(3));
        Assert.Equal(Money.FromRials(1_500_000), Money.Sum([a, b]));
        Assert.Equal(Money.Zero, Money.Sum([]));
    }

    [Fact]
    public void Comparison_and_signs()
    {
        var small = Money.FromRials(-1);
        var large = Money.FromRials(1);

        Assert.True(small < large);
        Assert.True(small.IsNegative);
        Assert.True(large.IsPositive);
        Assert.True(Money.Zero.IsZero);
        Assert.Equal(small, Money.Min(small, large));
        Assert.Equal(large, Money.Max(small, large));
    }

    [Fact]
    public void Overflow_throws_instead_of_wrapping()
    {
        var max = Money.FromRials(long.MaxValue);

        Assert.Throws<OverflowException>(() => max + Money.FromRials(1));
        Assert.Throws<OverflowException>(() => max.Multiply(2));
        Assert.Throws<OverflowException>(() => -Money.FromRials(long.MinValue));
    }

    [Fact]
    public void ToString_is_invariant_with_thousands_separators() =>
        Assert.Equal("1,234,500 IRR", Money.FromRials(1_234_500).ToString());
}
