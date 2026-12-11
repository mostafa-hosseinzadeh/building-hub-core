using BuildingHub.Web.Client.Formatting;

namespace BuildingHub.Web.Client.Tests.Formatting;

public sealed class MoneyTextTests
{
    [Theory]
    [InlineData(0, false, "0")]
    [InlineData(1_000, false, "1,000")]
    [InlineData(-1_234_567, false, "-1,234,567")]
    [InlineData(1_234_567, true, "۱٬۲۳۴٬۵۶۷")]
    public void Formats_with_group_separators(long rials, bool persian, string expected) =>
        Assert.Equal(expected, MoneyText.Format(rials, persian));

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
