using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;

namespace BuildingHub.Web.Client.Session;

/// <summary>
/// How this user sees numbers, dates and amounts (R-0003 FR-6, R-0018). Each value is the user's preference, or the
/// building's default when the user left it empty: digit style and currency unit from the building settings, the Jalali
/// calendar and Persian otherwise. Chosen at startup with the language, so a change reloads the page.
/// </summary>
public sealed record DisplayOptions(InterfaceLanguage Language, DigitStyle Digits, CalendarSystem Calendar, CurrencyUnit Currency)
{
    public static DisplayOptions Default { get; } = new(InterfaceLanguage.Fa, DigitStyle.Western, CalendarSystem.Jalali, CurrencyUnit.Irr);

    /// <summary>The options of the running page. Set once at startup (and by tests).</summary>
    public static DisplayOptions Current { get; set; } = Default;

    /// <summary>
    /// Resolves the options: a signed-in user's preference first, then the building default; for the language and
    /// digits of a visitor who is not signed in, the choice this browser remembers.
    /// </summary>
    public static DisplayOptions Resolve(
        UserPreferences? preferences,
        BuildingResponse? building,
        InterfaceLanguage? browserLanguage,
        DigitStyle? browserDigits) => new(
            preferences?.Language ?? browserLanguage ?? Default.Language,
            preferences?.Digits ?? building?.DefaultDigits ?? browserDigits ?? Default.Digits,
            preferences?.Calendar ?? Default.Calendar,
            preferences?.CurrencyUnit ?? building?.DefaultCurrencyUnit ?? Default.Currency);
}
