using System.Globalization;
using System.Text;

namespace BuildingHub.Domain.Common;

/// <summary>Iranian IBANs (شبا): <c>IR</c> followed by 24 digits, with the ISO 13616 mod-97 check. Spaces, hyphens,
/// lower case and Persian or Arabic digits are accepted (R-0020 FR-1, FR-3).</summary>
public static class Iban
{
    /// <summary>The IBAN as <c>IR</c> and 24 digits, or null when it is malformed or its check digits are wrong.</summary>
    public static string? Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var builder = new StringBuilder(26);
        foreach (var c in text.Trim())
        {
            if (c is ' ' or '-' or '\u200c')
            {
                continue;
            }

            var digit = CharUnicodeInfo.GetDecimalDigitValue(c);
            builder.Append(digit >= 0 ? (char)('0' + digit) : char.ToUpperInvariant(c));
        }

        var iban = builder.ToString();
        if (iban.Length != 26 || !iban.StartsWith("IR", StringComparison.Ordinal) || !iban.AsSpan(2).ContainsOnlyDigits())
        {
            return null;
        }

        return Mod97(iban) == 1 ? iban : null;
    }

    /// <summary>The ISO 7064 remainder of the IBAN moved to start after its first four characters, letters as numbers.</summary>
    private static int Mod97(string iban)
    {
        var remainder = 0;
        foreach (var c in iban[4..] + iban[..4])
        {
            var value = char.IsAsciiDigit(c) ? c - '0' : c - 'A' + 10;
            remainder = value >= 10 ? ((remainder * 100) + value) % 97 : ((remainder * 10) + value) % 97;
        }

        return remainder;
    }
}

file static class SpanDigits
{
    public static bool ContainsOnlyDigits(this ReadOnlySpan<char> span)
    {
        foreach (var c in span)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return true;
    }
}
