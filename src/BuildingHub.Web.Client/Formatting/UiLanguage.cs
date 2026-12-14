using System.Globalization;

namespace BuildingHub.Web.Client.Formatting;

/// <summary>
/// The interface language. The client runs with invariant globalization, where culture data such as
/// <see cref="CultureInfo.TwoLetterISOLanguageName"/> and <see cref="TextInfo.IsRightToLeft"/> is not available;
/// only the culture name is, so every language decision goes through here.
/// </summary>
public static class UiLanguage
{
    /// <summary>Whether the interface is Persian: Persian digits, right-to-left layout.</summary>
    public static bool IsPersian => IsPersianName(CultureInfo.CurrentUICulture.Name);

    /// <summary>The language code for the <c>lang</c> attribute.</summary>
    public static string Code => IsPersian ? "fa" : "en";

    internal static bool IsPersianName(string name) =>
        name.Equals("fa", StringComparison.OrdinalIgnoreCase) || name.StartsWith("fa-", StringComparison.OrdinalIgnoreCase);
}
