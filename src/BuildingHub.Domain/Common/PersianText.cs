using System.Globalization;
using System.Text;

namespace BuildingHub.Domain.Common;

/// <summary>Persian text as people type it on different keyboards: with Arabic letter forms, half-spaces and digits of
/// three scripts (R-0020 FR-2, FR-8). Every free text is stored cleaned, through <see cref="TextRules"/>, and every
/// search phrase is cleaned the same way.</summary>
public static class PersianText
{
    /// <summary>The zero-width non-joiner (half-space, نیم‌فاصله).</summary>
    public const string HalfSpace = "\u200C";

    /// <summary>The text for storing: Persian letters for the Arabic and presentation forms of them, Western digits,
    /// ordinary spaces for no-break ones, trimmed; null when nothing is left. Half-spaces stay, because they are part of
    /// the spelling, and so do line breaks. The text never gets longer.</summary>
    public static string? Clean(string? text) => string.IsNullOrWhiteSpace(text)
        ? null
        : Calendar.Digits.ToWestern(new string([.. text.Trim().Select(Letter)]));

    /// <summary>A search phrase for texts stored by <see cref="Clean"/>, with a space for each half-space; compare it with
    /// the stored text after the same replacement. Empty when there is nothing to search for.</summary>
    public static string SearchPhrase(string? text) => Clean(text)?.Replace(HalfSpace, " ", StringComparison.Ordinal).Trim() ?? "";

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

    /// <summary>The letter of the Persian keyboard for one that looks the same.</summary>
    internal static char Letter(char c) => c switch
    {
        '\u064A' or '\u0649' or (>= '\uFBFC' and <= '\uFBFF') or (>= '\uFEEF' and <= '\uFEF4') => '\u06CC', // ي ى and forms as ی
        '\u0643' or (>= '\uFB8E' and <= '\uFB91') or (>= '\uFED9' and <= '\uFEDC') => '\u06A9', // ك and forms as ک
        '\u06BE' => '\u0647', // ھ as ه
        '\u00A0' or '\u202F' => ' ', // no-break spaces
        _ => c,
    };
}
