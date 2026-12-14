using System.Globalization;

namespace BuildingHub.Web.Client.Formatting;

/// <summary>
/// Areas, counts and shares as typed and shown: Western digits on screen (ADR 0019); Persian and Arabic-Indic digits
/// and the Persian decimal separator accepted in input (R-0018 FR-3).
/// </summary>
public static class NumberText
{
    public static string Format(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    public static string Format(decimal? value) => value is { } v ? Format(v) : DateText.Missing;

    public static string Format(int value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Format(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? DateText.Missing;

    public static bool TryParseDecimal(string? text, out decimal value)
    {
        value = 0;
        return Normalize(text) is { } clean
            && decimal.TryParse(clean, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }

    public static bool TryParseInt(string? text, out int value)
    {
        value = 0;
        return Normalize(text) is { } clean && int.TryParse(clean, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }

    private static string? Normalize(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? null
            : BuildingHub.Domain.Calendar.Digits.ToWestern(text.Trim()).Replace('٫', '.').Replace('/', '.').Replace('−', '-');
}
