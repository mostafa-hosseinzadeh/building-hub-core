namespace BuildingHub.Web.Client.Formatting;

/// <summary>Names and texts the building keeps in Persian and English, such as accounts and rules. A missing English
/// one shows the Persian (R-0006 FR-2).</summary>
public static class LocalText
{
    public static string Of(string persian, string? english) => UiLanguage.IsPersian || string.IsNullOrWhiteSpace(english) ? persian : english;

    /// <summary>The <c>lang</c> of a Persian text on an English page, for screen readers; null when it needs none.</summary>
    public static string? LanguageOf(string? english) => !UiLanguage.IsPersian && string.IsNullOrWhiteSpace(english) ? "fa" : null;
}
