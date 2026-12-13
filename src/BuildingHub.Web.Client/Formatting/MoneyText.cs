using System.Globalization;
using System.Text;

namespace BuildingHub.Web.Client.Formatting;

/// <summary>Formats and parses whole-rial amounts with thousands separators (R-0018).</summary>
public static class MoneyText
{
    /// <summary>The Arabic thousands separator, accepted in input.</summary>
    public const char PersianGroupSeparator = '٬';

    /// <summary>Western digits with comma separators in every language; Persian shapes come from the font (ADR 0019).</summary>
    public static string Format(long rials) => rials.ToString("#,0", CultureInfo.InvariantCulture);

    /// <summary>
    /// Accepts Western, Persian and Arabic-Indic digits, an optional leading minus sign, and any of the common
    /// thousands separators (comma, Arabic comma, Arabic thousands separator, apostrophe, space). Decimals are refused:
    /// amounts are whole rials.
    /// </summary>
    public static bool TryParse(string? text, out long rials)
    {
        rials = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var cleaned = new StringBuilder(text.Length);
        foreach (var c in BuildingHub.Domain.Calendar.Digits.ToWestern(text.Trim()))
        {
            if (c is ',' or '،' or PersianGroupSeparator or '\'' or ' ' or ' ' or ' ')
            {
                continue;
            }

            cleaned.Append(c is '−' ? '-' : c);
        }

        return long.TryParse(cleaned.ToString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out rials);
    }
}
