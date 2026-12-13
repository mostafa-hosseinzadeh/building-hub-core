using System.Globalization;
using System.Resources;

namespace BuildingHub.Infrastructure.Email;

/// <summary>Email text in Persian and English, from <c>EmailText.resx</c> and <c>EmailText.fa.resx</c> (FE-19).</summary>
internal static class EmailText
{
    private static readonly ResourceManager Resources = new("BuildingHub.Infrastructure.Email.EmailText", typeof(EmailText).Assembly);
    private static readonly CultureInfo Persian = CultureInfo.GetCultureInfo("fa");

    public static string Get(string name, bool persian) =>
        Resources.GetString(name, persian ? Persian : CultureInfo.InvariantCulture)
            ?? throw new InvalidOperationException($"Email text {name} is missing.");
}
