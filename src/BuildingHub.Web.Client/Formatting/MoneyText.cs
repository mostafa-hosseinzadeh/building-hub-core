using System.Globalization;
using System.Text;

namespace BuildingHub.Web.Client.Formatting;

/// <summary>Formats and parses whole-rial amounts with thousands separators (R-0018).</summary>
public static class MoneyText
{
    /// <summary>The Arabic thousands separator used with Persian digits.</summary>
    public const char PersianGroupSeparator = '٬';

    public static string Format(long rials, bool persianDigits)
    {
        var text = rials.ToString("#,0", CultureInfo.InvariantCulture);
        return persianDigits ? PersianDigits.ToPersian(text).Replace(',', PersianGroupSeparator) : text;
    }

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
        foreach (var c in PersianDigits.ToWestern(text.Trim()))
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
