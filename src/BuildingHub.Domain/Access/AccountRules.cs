using System.Text.RegularExpressions;

namespace BuildingHub.Domain.Access;

/// <summary>Rules for login names and phone numbers of user accounts (R-0003 FR-3). Phone numbers are unique per
/// account; user names never look like phone numbers, so one login field can take either.</summary>
public static partial class AccountRules
{
    public const int DisplayNameMaxLength = 100;
    public const int EmailMaxLength = 254;
    public const int PasswordMinLength = 10;
    public const int PasswordMaxLength = 128;

    /// <summary>Lower-case letters, digits, dot, underscore and hyphen; starts with a letter; 3 to 50 characters.</summary>
    public static bool IsValidUserName(string userName) => UserNamePattern().IsMatch(userName);

    /// <summary>The stored form of a phone number: Western digits only, with an Iranian country prefix (+98 or 0098)
    /// turned into a leading zero. Returns null when the input is not a plausible phone number (8 to 15 digits).</summary>
    public static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return null;
        }

        var text = Calendar.Digits.ToWestern(phone.Trim());
        var plus = text.StartsWith('+');
        var digits = new string([.. (plus ? text[1..] : text).Where(c => c is not (' ' or '-' or '(' or ')'))]);
        if (!digits.All(char.IsAsciiDigit))
        {
            return null;
        }

        if (plus && digits.StartsWith("98", StringComparison.Ordinal))
        {
            digits = "0" + digits[2..];
        }
        else if (digits.StartsWith("0098", StringComparison.Ordinal))
        {
            digits = "0" + digits[4..];
        }
        else if (plus)
        {
            digits = "+" + digits;
        }

        var count = digits.Count(char.IsAsciiDigit);
        return count is >= 8 and <= 15 ? digits : null;
    }

    public static bool IsPlausibleEmail(string email) =>
        email.Length <= EmailMaxLength && EmailPattern().IsMatch(email);

    [GeneratedRegex("^[a-z][a-z0-9._-]{2,49}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex UserNamePattern();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex EmailPattern();
}
