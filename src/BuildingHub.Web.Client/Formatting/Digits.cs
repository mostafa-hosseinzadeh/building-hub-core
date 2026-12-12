namespace BuildingHub.Web.Client.Formatting;

/// <summary>Converts between Western digits and Persian digits for display and input.</summary>
public static class PersianDigits
{
    public static string ToPersian(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return string.Create(text.Length, text, static (span, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                var c = source[i];
                span[i] = c is >= '0' and <= '9' ? (char)('۰' + (c - '0')) : c;
            }
        });
    }

    /// <summary>Persian (U+06F0–U+06F9) and Arabic-Indic (U+0660–U+0669) digits become Western digits.</summary>
    public static string ToWestern(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return string.Create(text.Length, text, static (span, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                var c = source[i];
                span[i] = c switch
                {
                    >= '۰' and <= '۹' => (char)('0' + (c - '۰')),
                    >= '٠' and <= '٩' => (char)('0' + (c - '٠')),
                    _ => c,
                };
            }
        });
    }
}
