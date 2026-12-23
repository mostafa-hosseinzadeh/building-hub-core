using System.Globalization;
using System.Text;

namespace BuildingHub.Domain.Common;

/// <summary>Persian text as people type it: with Arabic letter forms, half-spaces and digits of three scripts (R-0020
/// FR-2, FR-8).</summary>
public static class PersianText
{
    /// <summary>The text for storing: Arabic yeh and kaf as Persian ones, runs of spaces as one, trimmed.</summary>
    public static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var letters = new string([.. text.Select(Letter)]);
        return string.Join(' ', letters.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>The text for searching and comparing names: also without spaces, half-spaces and marks, with teh
    /// marbuta as heh, every form of alef, waw and yeh with a hamza as the plain letter, Western digits and lower case.
    /// Looser than <see cref="Identity.PersonNames"/>, which decides who may be linked to a record.</summary>
    public static string SearchKey(string? text)
    {
        var builder = new StringBuilder(text?.Length ?? 0);
        foreach (var c in Calendar.Digits.ToWestern(text ?? "").Select(Letter))
        {
            var letter = c switch
            {
                '\u0629' or '\u06C0' or '\u06C2' or '\u06C3' or '\u06D5' => '\u0647', // ة ۀ ۂ ۃ ە as ه
                '\u0622' or '\u0623' or '\u0625' or '\u0671' => '\u0627', // آ أ إ ٱ as ا
                '\u0624' => '\u0648', // ؤ as و
                '\u0626' => '\u06CC', // ئ as ی
                '\u0621' or '\u0640' => '\0', // a hamza on its own, tatweel
                _ => c,
            };
            // Vowel and hamza marks are non-spacing; half-spaces and direction marks are format characters.
            if (letter != '\0' && !char.IsWhiteSpace(letter)
                && char.GetUnicodeCategory(letter) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.Format))
            {
                builder.Append(char.ToLowerInvariant(letter));
            }
        }

        return builder.ToString();
    }

    private static char Letter(char c) => c switch
    {
        '\u064A' or '\u0649' => '\u06CC', // ي ى as ی
        '\u0643' => '\u06A9', // ك as ک
        _ => c,
    };
}
