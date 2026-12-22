namespace BuildingHub.Web.Client.Components;

/// <summary>What the browser does with a chosen file before the upload (R-0017 FR-1, FR-2). The server checks the
/// content itself; this saves sending what it would refuse, and makes phone photos fit its limits.</summary>
public static class UploadRules
{
    /// <summary>The longest sides, in pixels, that a picture over the limit is drawn in, one after the other until it fits
    /// (R-0017 FR-1). At the default limit a photographed A4 page usually ends at 1300 to 1600, which stays readable.</summary>
    public static readonly IReadOnlyList<int> ShrunkSides = [3000, 2400, 2000, 1600, 1300, 1000, 800];

    /// <summary>The largest picture the browser is asked to make smaller; no phone photo comes near it.</summary>
    public const long MaxOriginalSize = 60 * 1024 * 1024;

    private const string Jpeg = "image/jpeg";
    private const string Png = "image/png";
    private const string WebP = "image/webp";
    private const string Pdf = "application/pdf";

    /// <summary>The <c>accept</c> value of the file input.</summary>
    public static string Accept(bool imagesOnly) => string.Join(',', imagesOnly ? [Jpeg, Png, WebP] : [Jpeg, Png, WebP, Pdf]);

    /// <summary>The type by the file's extension, because browsers give no type for some files; null when it is not an
    /// accepted one.</summary>
    public static string? TypeOf(string name, bool imagesOnly)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Path.GetExtension(name).ToUpperInvariant() switch
        {
            ".JPG" or ".JPEG" => Jpeg,
            ".PNG" => Png,
            ".WEBP" => WebP,
            ".PDF" when !imagesOnly => Pdf,
            _ => null,
        };
    }

    /// <summary>The format to draw a picture in when it is made smaller, or null for a file that is not a picture. PNG
    /// keeps its format for its transparent parts; not every browser can write WebP.</summary>
    public static string? ShrunkType(string type) => type switch
    {
        Jpeg or WebP => Jpeg,
        Png => Png,
        _ => null,
    };
}
