namespace BuildingHub.Web.Client.Components;

/// <summary>What the browser does with a chosen file before the upload (R-0017 FR-1, FR-2). The server checks the
/// content itself; this saves sending what it would refuse, and makes phone photos fit its limits.</summary>
public static class UploadRules
{
    /// <summary>The server's limit (<c>StoredFile.MaxSize</c>).</summary>
    public const long MaxSize = 5 * 1024 * 1024;

    /// <summary>Pictures above this size are made smaller first. Smaller ones go as they are: they are quick to send
    /// and practically always under the server's 25 megapixels.</summary>
    public const long ShrinkAbove = 1024 * 1024;

    /// <summary>The longest side of a picture made smaller, in pixels: a photographed A4 page stays easy to read at the
    /// first size. The others follow only while the picture is still above <see cref="MaxSize"/>.</summary>
    public static readonly IReadOnlyList<int> ShrunkSides = [3000, 2000, 1400];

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

    /// <summary>The format to draw a large picture in when it is made smaller, or null when the file goes as it is. PNG
    /// keeps its format for its transparent parts; not every browser can write WebP.</summary>
    public static string? ShrinkTo(string type, long size) => size <= ShrinkAbove ? null : type switch
    {
        Jpeg or WebP => Jpeg,
        Png => Png,
        _ => null,
    };
}
