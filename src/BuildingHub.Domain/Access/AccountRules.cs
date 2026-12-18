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
    public const int PhoneMaxLength = 16;
    private const string IranCode = "98";
    private const int IranNationalLength = 10;

    /// <summary>Lower-case letters, digits, dot, underscore and hyphen; starts with a letter; 3 to 50 characters.</summary>
    public static bool IsValidUserName(string userName) => UserNamePattern().IsMatch(userName);

    /// <summary>The stored form of a phone number: international form, <c>+</c> and digits only (E.164, R-0003
    /// FR-8). Iranian numbers may be typed with a leading zero (<c>0912…</c>), as <c>0098…</c> or without the zero
    /// (<c>912…</c>); they always have ten digits after <c>+98</c>. Other countries need <c>+</c> or <c>00</c>.
    /// Persian and Arabic digits, spaces, hyphens and brackets are accepted. Returns null when the input is not a
    /// plausible phone number.</summary>
    /// <summary>A typed TOTP or recovery code without spaces and dashes, with Persian and Arabic digits as ASCII.</summary>
    public static string NormalizeCode(string? code) =>
        new([.. (code ?? "").Where(c => !char.IsWhiteSpace(c) && c != '-').Select(c => c switch
        {
            >= '۰' and <= '۹' => (char)('0' + (c - '۰')),
            >= '٠' and <= '٩' => (char)('0' + (c - '٠')),
            _ => c,
        })]);

    public static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return null;
        }

        var text = Calendar.Digits.ToWestern(phone.Trim());
        var plus = text.StartsWith('+');
        var digits = new string([.. (plus ? text[1..] : text).Where(c => c is not (' ' or '-' or '(' or ')'))]);
        if (digits.Length == 0 || !digits.All(char.IsAsciiDigit))
        {
            return null;
        }

        string international;
        if (plus)
        {
            international = digits;
        }
        else if (digits.StartsWith("00", StringComparison.Ordinal))
        {
            international = digits[2..];
        }
        else if (digits.StartsWith('0'))
        {
            international = IranCode + digits[1..];
        }
        else if (digits.Length == IranNationalLength && digits.StartsWith('9'))
        {
            international = IranCode + digits;
        }
        else
        {
            return null;
        }

        if (international.StartsWith('0'))
        {
            return null;
        }

        if (international.StartsWith(IranCode, StringComparison.Ordinal)
            ? international.Length != IranCode.Length + IranNationalLength
            : international.Length is < 8 or > 15)
        {
            return null;
        }

        return "+" + international;
    }

    /// <summary>The last four digits of a phone number, for audit events and masked views.</summary>
    public static string MaskPhone(string? phone) =>
        phone is null ? "" : "…" + phone[Math.Max(0, phone.Length - 4)..];

    public static bool IsPlausibleEmail(string email) =>
        email.Length <= EmailMaxLength && EmailPattern().IsMatch(email);

    [GeneratedRegex("^[a-z][a-z0-9._-]{2,49}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex UserNamePattern();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex EmailPattern();
}
