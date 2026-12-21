namespace BuildingHub.Domain.Files;

/// <summary>The only kinds of file the application keeps (R-0017 FR-1).</summary>
public enum FileType
{
    Jpeg,
    Png,
    WebP,
    Pdf,
}

/// <summary>What the application knows about each <see cref="FileType"/>. The type of an upload comes from its first
/// bytes, never from its name or the content type the browser sends (R-0017 FR-1, AC-1).</summary>
public static class FileTypes
{
    private static ReadOnlySpan<byte> JpegStart => [0xFF, 0xD8, 0xFF];

    private static ReadOnlySpan<byte> PngStart => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>The type the content's signature shows, or null when it is none of the allowed ones.</summary>
    public static FileType? Detect(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith(JpegStart))
        {
            return FileType.Jpeg;
        }

        if (content.StartsWith(PngStart))
        {
            return FileType.Png;
        }

        if (content.Length >= 12 && content.StartsWith("RIFF"u8) && content[8..].StartsWith("WEBP"u8))
        {
            return FileType.WebP;
        }

        // Readers accept a PDF header after other bytes; only a file that starts with it is accepted here, so that no
        // other format hides in front of it.
        return content.StartsWith("%PDF-"u8) ? FileType.Pdf : null;
    }

    public static bool IsImage(this FileType type) => type != FileType.Pdf;

    public static string ContentType(this FileType type) => type switch
    {
        FileType.Jpeg => "image/jpeg",
        FileType.Png => "image/png",
        FileType.WebP => "image/webp",
        FileType.Pdf => "application/pdf",
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    public static string Extension(this FileType type) => type switch
    {
        FileType.Jpeg => ".jpg",
        FileType.Png => ".png",
        FileType.WebP => ".webp",
        FileType.Pdf => ".pdf",
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };
}
