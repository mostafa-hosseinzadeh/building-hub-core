namespace BuildingHub.Domain.Calendar;

/// <summary>Converts Persian (U+06F0–U+06F9) and Arabic-Indic (U+0660–U+0669) digits to Western digits.</summary>
internal static class Digits
{
    public static string ToWestern(string text) =>
        string.Create(text.Length, text, static (span, source) =>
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
