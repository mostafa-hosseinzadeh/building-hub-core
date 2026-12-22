namespace BuildingHub.Domain.Files;

public static class FileErrors
{
    /// <summary>The upload is over 5 MB, or the stored file is over the building's limit (R-0017 FR-1).</summary>
    public const string TooLarge = "files.too_large";

    /// <summary>The content is not a JPEG, PNG, WebP or PDF, whatever its name says (R-0017 FR-1, AC-1), or the record
    /// takes images only.</summary>
    public const string TypeNotAllowed = "files.type_not_allowed";

    /// <summary>The image is damaged or incomplete, so it cannot be re-encoded (R-0017 FR-2).</summary>
    public const string ImageUnreadable = "files.image_unreadable";

    /// <summary>The image has more pixels than the server decodes.</summary>
    public const string ImageTooLarge = "files.image_too_large";

    /// <summary>More files than the record takes; a field error.</summary>
    public const string TooMany = "files.too_many";

    /// <summary>The user has too many uploads that no record uses yet.</summary>
    public const string TooManyUnused = "files.too_many_unused";
}
