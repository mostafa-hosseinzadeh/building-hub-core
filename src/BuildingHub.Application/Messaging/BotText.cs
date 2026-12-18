using System.Globalization;
using System.Resources;

namespace BuildingHub.Application.Messaging;

/// <summary>The bot's text in Persian and English, from <c>BotText.resx</c> and <c>BotText.fa.resx</c> (FE-19).</summary>
public sealed class BotText(bool persian)
{
    private static readonly ResourceManager Resources = new("BuildingHub.Application.Messaging.BotText", typeof(BotText).Assembly);
    private static readonly CultureInfo Persian = CultureInfo.GetCultureInfo("fa");

    public bool IsPersian => persian;

    /// <summary>Persian unless the messenger says the person uses English (Bale sends no language).</summary>
    public static BotText For(string? languageCode) =>
        new(languageCode is null || !languageCode.StartsWith("en", StringComparison.OrdinalIgnoreCase));

    public string this[string name] =>
        Resources.GetString(name, persian ? Persian : CultureInfo.InvariantCulture)
            ?? throw new InvalidOperationException($"Bot text {name} is missing.");

    public string Format(string name, params object[] values) =>
        string.Format(persian ? Persian : CultureInfo.InvariantCulture, this[name], values);
}
