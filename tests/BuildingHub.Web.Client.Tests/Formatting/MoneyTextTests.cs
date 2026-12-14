using BuildingHub.Web.Client.Formatting;

namespace BuildingHub.Web.Client.Tests.Formatting;

public sealed class MoneyTextTests
{
    // Western digits in every language; the font draws Persian shapes when chosen (ADR 0019, R-0018 FR-3).
    [Theory]
    [InlineData(0, "0")]
    [InlineData(1_000, "1,000")]
    [InlineData(-1_234_567, "-1,234,567")]
    public void Formats_with_group_separators_and_western_digits(long rials, string expected) =>
        Assert.Equal(expected, MoneyText.Format(rials));

    [Fact]
    public void Persian_digits_are_accepted_as_input_r0018_ac4()
    {
        Assert.True(MoneyText.TryParse("۱۲۵۰۰۰۰", out var rials));
        Assert.Equal(1_250_000, rials);
    }

    [Theory]
    [InlineData("-۵۰۰", -500)]
    [InlineData("−500", -500)]
    [InlineData("۱،۰۰۰", 1_000)]
    public void Parses_signs_and_separators(string text, long expected)
    {
        Assert.True(MoneyText.TryParse(text, out var rials));
        Assert.Equal(expected, rials);
    }
}
