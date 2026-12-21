using BuildingHub.Domain.Buildings;

namespace BuildingHub.Domain.Tests.Buildings;

public sealed class BuildingTests
{
    private static readonly DateOnly GoLive = new(2026, 3, 21);

    [Fact]
    public void A_building_defaults_to_tehran_time_and_a_farvardin_fiscal_year()
    {
        var building = Building.Create("  Sample Tower ", null, null, GoLive, CurrencyUnit.Irt, DigitStyle.Western).Value;

        Assert.Equal("Sample Tower", building.Name);
        Assert.Equal("Asia/Tehran", building.TimeZone);
        Assert.Equal((1, 1), (building.FiscalYearStartMonth, building.FiscalYearStartDay));
        Assert.False(building.IsLive);
    }

    [Theory]
    [InlineData("", "name", "validation.required")]
    [InlineData("   ", "name", "validation.required")]
    public void A_name_is_required(string name, string field, string code)
    {
        var result = Building.Create(name, null, null, GoLive, CurrencyUnit.Irr, DigitStyle.Western);

        Assert.Contains(result.Errors, e => e.Field == field && e.Code == code);
    }

    [Fact]
    public void Long_text_is_refused()
    {
        var result = Building.Create(new string('a', 201), new string('b', 501), null, GoLive, CurrencyUnit.Irr, DigitStyle.Western);

        Assert.Equal(["name", "address"], result.Errors.Select(e => e.Field));
        Assert.All(result.Errors, e => Assert.Equal("validation.too_long", e.Code));
    }

    [Fact]
    public void The_go_live_date_is_within_the_official_calendar()
    {
        var result = Building.Create("Sample", null, null, DateOnly.MinValue, CurrencyUnit.Irr, DigitStyle.Western);

        var error = Assert.Single(result.Errors);
        Assert.Equal(("goLiveDate", "validation.out_of_range"), (error.Field, error.Code));
    }

    [Theory]
    [InlineData("Mars/Olympus")]
    [InlineData("UTC")]
    [InlineData("Iran Standard Time")]
    public void Only_known_iana_zones_are_accepted(string zone)
    {
        var result = Building.Create("Sample", null, zone, GoLive, CurrencyUnit.Irr, DigitStyle.Western);

        Assert.Equal("validation.invalid_time_zone", Assert.Single(result.Errors).Code);
    }

    [Fact]
    public void The_business_date_follows_the_building_time_zone()
    {
        var building = Building.Create("Sample", null, "Asia/Tehran", GoLive, CurrencyUnit.Irr, DigitStyle.Western).Value;

        // 21:00 UTC is 00:30 the next day in Tehran (UTC+03:30).
        Assert.Equal(new DateOnly(2026, 6, 2), building.DateOf(new DateTimeOffset(2026, 6, 1, 21, 0, 0, TimeSpan.Zero)));
        Assert.Equal(new DateOnly(2026, 6, 1), building.DateOf(new DateTimeOffset(2026, 6, 1, 20, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void Settings_change_while_not_live()
    {
        var building = Building.Create("Sample Tower", null, null, GoLive, CurrencyUnit.Irt, DigitStyle.Western).Value;

        var errors = building.ChangeSettings(" New Name ", "Addr", "Asia/Tehran", GoLive.AddDays(10), CurrencyUnit.Irr, DigitStyle.Persian);

        Assert.Empty(errors);
        Assert.Equal(("New Name", GoLive.AddDays(10), CurrencyUnit.Irr, DigitStyle.Persian), (building.Name, building.GoLiveDate, building.DefaultCurrencyUnit, building.DefaultDigits));
    }

    [Fact]
    public void Invalid_settings_leave_the_building_unchanged()
    {
        var building = Building.Create("Sample Tower", null, null, GoLive, CurrencyUnit.Irt, DigitStyle.Western).Value;

        var errors = building.ChangeSettings("", null, "Nowhere/Zone", GoLive, CurrencyUnit.Irt, DigitStyle.Western);

        Assert.Contains(errors, e => e.Field == "name");
        Assert.Contains(errors, e => e.Field == "timeZone");
        Assert.Equal(("Sample Tower", "Asia/Tehran"), (building.Name, building.TimeZone));
    }
}
