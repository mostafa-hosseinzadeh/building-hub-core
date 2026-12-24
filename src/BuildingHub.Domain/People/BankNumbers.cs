using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.People;

/// <summary>What a bank number is (R-0020 FR-1, R-0027 FR-4).</summary>
public enum BankNumberKind
{
    /// <summary><c>IR</c> and 24 digits.</summary>
    Iban,

    /// <summary>16 digits.</summary>
    Card,

    /// <summary>An account number, digits only; it needs the bank's name.</summary>
    Account,
}

/// <summary>Normalises and checks bank numbers (R-0020 FR-2, FR-3).</summary>
public static class BankNumbers
{
    public const int CardLength = 16;
    public const int AccountMinLength = 5;
    public const int AccountMaxLength = 24;

    /// <summary>The longest normalised number: an IBAN.</summary>
    public const int MaxLength = 26;

    /// <summary>The number with Western digits and without spaces, dashes and a trailing point, or null when it is not
    /// of <paramref name="kind"/>. Wrong check digits do not refuse it.</summary>
    public static string? Normalize(BankNumberKind kind, string? text)
    {
        if (kind == BankNumberKind.Iban)
        {
            return Iban.Clean(text);
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var digits = new string([.. Calendar.Digits.ToWestern(text.Trim()).TrimEnd('.').Where(c => c is not (' ' or '-' or '\u200c'))]);
        if (!digits.All(char.IsAsciiDigit))
        {
            return null;
        }

        return kind == BankNumberKind.Card
            ? digits.Length == CardLength ? digits : null
            : digits.Length is >= AccountMinLength and <= AccountMaxLength ? digits : null;
    }

    /// <summary>What those who may not see a whole number get (R-0020 FR-9).</summary>
    public static string Last4(string number)
    {
        ArgumentNullException.ThrowIfNull(number);
        return number[^4..];
    }

    /// <summary>False when the check digits of a normalised IBAN (ISO 13616) or card (Luhn) are wrong; account numbers
    /// have none. A warning, not an error (R-0020 FR-3).</summary>
    public static bool HasValidCheckDigits(BankNumberKind kind, string number)
    {
        ArgumentNullException.ThrowIfNull(number);
        return kind switch
        {
            BankNumberKind.Iban => Iban.HasValidCheckDigits(number),
            BankNumberKind.Card => Luhn(number) == 0,
            _ => true,
        };
    }

    private static int Luhn(string digits)
    {
        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
        {
            var value = digits[^(i + 1)] - '0';
            if (i % 2 == 1)
            {
                value *= 2;
                value = value > 9 ? value - 9 : value;
            }

            sum += value;
        }

        return sum % 10;
    }
}
