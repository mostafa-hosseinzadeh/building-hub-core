using BuildingHub.Domain.Calendar;

namespace BuildingHub.Domain.Tests.Calendar;

public sealed class SolarHijriDateTests
{
    [Theory]
    [InlineData("1404/02/11")]
    [InlineData("1404-02-11")]
    [InlineData("1404/2/11")]
    [InlineData("۱۴۰۴/۰۲/۱۱")]
    [InlineData("١٤٠٤/٠٢/١١")]
    [InlineData(" 1404/02/11 ")]
    public void Parses_common_forms(string text)
    {
        Assert.True(SolarHijriDate.TryParse(text, out var date));
        Assert.Equal(SolarHijriDate.Create(1404, 2, 11), date);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("04/02/11")]
    [InlineData("1404/02")]
    [InlineData("1404/02/011")]
    [InlineData("1404/12/30")]
    [InlineData("1404/+2/11")]
    public void Rejects_invalid_text(string? text) => Assert.False(SolarHijriDate.TryParse(text, out _));

    [Fact]
    public void Formats_with_western_digits_and_padding() =>
        Assert.Equal("1404/02/07", SolarHijriDate.Create(1404, 2, 7).ToString());

    [Fact]
    public void Orders_by_year_month_day() =>
        Assert.True(SolarHijriDate.Create(1403, 12, 30) < SolarHijriDate.Create(1404, 1, 1));
}
