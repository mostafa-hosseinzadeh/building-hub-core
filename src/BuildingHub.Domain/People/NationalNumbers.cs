namespace BuildingHub.Domain.People;

/// <summary>Iranian national numbers: the national code of a natural person (کد ملی) and the national ID of a legal
/// person (شناسه ملی), each with its check digit. Persian and Arabic digits, spaces and hyphens are accepted.</summary>
public static class NationalNumbers
{
    private static readonly int[] LegalWeights = [29, 27, 23, 19, 17, 29, 27, 23, 19, 17];

    /// <summary>The 10-digit national code, or null when it is malformed or its check digit is wrong.</summary>
    public static string? NormalizeNationalCode(string? text)
    {
        var digits = Digits(text);
        if (digits is not { Length: 10 } || digits.All(c => c == digits[0]))
        {
            return null;
        }

        var sum = 0;
        for (var i = 0; i < 9; i++)
        {
            sum += (digits[i] - '0') * (10 - i);
        }

        var remainder = sum % 11;
        var check = digits[9] - '0';
        return (remainder < 2 ? check == remainder : check == 11 - remainder) ? digits : null;
    }

    /// <summary>The 11-digit national ID of a company or organisation, or null when it is malformed or its check digit
    /// is wrong.</summary>
    public static string? NormalizeLegalId(string? text)
    {
        var digits = Digits(text);
        if (digits is not { Length: 11 })
        {
            return null;
        }

        var offset = digits[9] - '0' + 2;
        var sum = 0;
        for (var i = 0; i < 10; i++)
        {
            sum += (digits[i] - '0' + offset) * LegalWeights[i];
        }

        var remainder = sum % 11;
        return (remainder == 10 ? 0 : remainder) == digits[10] - '0' ? digits : null;
    }

    private static string? Digits(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var digits = new string([.. Calendar.Digits.ToWestern(text.Trim()).Where(c => c is not (' ' or '-'))]);
        return digits.All(char.IsAsciiDigit) ? digits : null;
    }
}
