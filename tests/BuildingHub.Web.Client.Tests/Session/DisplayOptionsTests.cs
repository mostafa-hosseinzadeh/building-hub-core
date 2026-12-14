using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Web.Client.Session;

namespace BuildingHub.Web.Client.Tests.Session;

/// <summary>The language, digit style, calendar and currency unit a page uses (R-0018; ADR 0019).</summary>
public sealed class DisplayOptionsTests
{
    private static readonly BuildingResponse PersianDigitsBuilding =
        ClientTestContext.SampleBuilding with { DefaultDigits = DigitStyle.Persian, DefaultCurrencyUnit = CurrencyUnit.Irt };

    [Fact]
    public void Without_any_choice_the_defaults_apply()
    {
        Assert.Equal(DisplayOptions.Default, DisplayOptions.Resolve(null, null, null, null));
        Assert.Equal(new DisplayOptions(InterfaceLanguage.Fa, DigitStyle.Western, CalendarSystem.Jalali, CurrencyUnit.Irr), DisplayOptions.Default);
    }

    [Fact]
    public void The_building_default_digit_style_applies_to_a_user_without_their_own_r0018_ac7()
    {
        var options = DisplayOptions.Resolve(new UserPreferences(null, null, null, null), PersianDigitsBuilding, null, DigitStyle.Western);

        Assert.Equal(DigitStyle.Persian, options.Digits);
        Assert.Equal(CurrencyUnit.Irt, options.Currency);
    }

    [Fact]
    public void A_users_own_digit_style_overrides_the_building_default_r0018_ac7()
    {
        var options = DisplayOptions.Resolve(new UserPreferences(InterfaceLanguage.En, CurrencyUnit.Irr, DigitStyle.Western, CalendarSystem.Gregorian), PersianDigitsBuilding, InterfaceLanguage.Fa, DigitStyle.Persian);

        Assert.Equal(new DisplayOptions(InterfaceLanguage.En, DigitStyle.Western, CalendarSystem.Gregorian, CurrencyUnit.Irr), options);
    }

    [Fact]
    public void A_visitor_gets_the_choice_this_browser_remembers()
    {
        var options = DisplayOptions.Resolve(null, null, InterfaceLanguage.En, DigitStyle.Persian);

        Assert.Equal(InterfaceLanguage.En, options.Language);
        Assert.Equal(DigitStyle.Persian, options.Digits);
    }
}
