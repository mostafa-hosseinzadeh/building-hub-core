using System.Reflection;
using System.Xml.Linq;
using BuildingHub.Contracts.Errors;

namespace BuildingHub.Web.Client.Tests.Session;

/// <summary>Every text exists in Persian and English (FE-19), and every stable error code the server sends has a
/// text, so no user sees a bare reference for a known refusal (FE-14).</summary>
public sealed class ResourceTests
{
    // A server error has no text of its own: the page shows the generic text with the reference for support.
    private static readonly HashSet<string> Generic = [ErrorCodes.ServerError];

    private static readonly string Folder = Path.Combine(FindRoot(), "src", "BuildingHub.Web.Client", "Resources");

    private static HashSet<string> Keys(string file) =>
        [.. XDocument.Load(Path.Combine(Folder, file)).Root!.Elements("data").Select(d => (string)d.Attribute("name")!)];

    [Fact]
    public void Persian_and_English_have_the_same_texts()
    {
        var en = Keys("Strings.resx");
        var fa = Keys("Strings.fa.resx");

        Assert.Empty(en.Except(fa));
        Assert.Empty(fa.Except(en));
    }

    [Fact]
    public void Every_error_code_has_a_text()
    {
        var keys = Keys("Strings.resx");
        var codes = typeof(ErrorCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f is { IsLiteral: true } && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!);

        var missing = codes.Where(c => !Generic.Contains(c) && !keys.Contains("Error." + c) && !keys.Contains("Field." + c)).ToList();

        Assert.True(missing.Count == 0, "No text for: " + string.Join(", ", missing));
    }

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "BuildingHub.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("The repository root was not found.");
    }
}
