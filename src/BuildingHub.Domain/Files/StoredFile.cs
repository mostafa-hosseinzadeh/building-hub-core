using System.Globalization;
using System.Text;
using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Files;

/// <summary>
/// The metadata of an uploaded file (<c>Files.StoredFile</c>, R-0017); its content is in the file storage under
/// <see cref="StorageKey"/>, never in the database. A file is uploaded first and belongs to its uploader alone until a
/// record takes it (<see cref="Link"/>); from then on it is read only through that record (FR-4), and the record's
/// foreign key keeps it from being deleted (FR-5). <see cref="TenantId"/> is the owning record's building, null for an
/// upload no record uses yet and for files of central records.
/// </summary>
public sealed class StoredFile : TrackedEntity
{
    /// <summary>The largest upload the server reads, 5 MB; no building's own limit is above it (R-0017 FR-1).</summary>
    public const int MaxSize = 5 * 1024 * 1024;

    /// <summary>The largest stored file of a building without a limit of its own, and of central records: 512 KB (R-0017
    /// FR-1).</summary>
    public const int DefaultMaxSize = 512 * 1024;

    public const int NameMaxLength = 200;

    public const int StorageKeyLength = 64;

    /// <summary>How long an upload waits for a record before it is deleted.</summary>
    public static readonly TimeSpan UnusedKeptFor = TimeSpan.FromHours(24);

    /// <summary>The most uploads of one user that wait for a record.</summary>
    public const int MaxUnusedPerUser = 20;

    private const char ZeroWidthNonJoiner = '\u200C';
    private const char ZeroWidthJoiner = '\u200D';

    private StoredFile()
    {
        StorageKey = "";
        OriginalName = "";
        Sha256 = "";
    }

    public long? TenantId { get; private set; }

    /// <summary>A random name with no meaning (FR-3): 64 hexadecimal digits.</summary>
    public string StorageKey { get; private set; }

    /// <summary>The name the user's file had, cleaned (<see cref="CleanName"/>); shown and offered for the download only.</summary>
    public string OriginalName { get; private set; }

    public FileType Type { get; private set; }

    /// <summary>The size of the stored content, which for an image differs from the upload's.</summary>
    public long Size { get; private set; }

    /// <summary>The hash of the stored content, in upper-case hexadecimal digits.</summary>
    public string Sha256 { get; private set; }

    public long UploadedByUserId { get; private set; }

    public DateTimeOffset UploadedAt { get; private set; }

    /// <summary>When a record took the file; null while none uses it.</summary>
    public DateTimeOffset? LinkedAt { get; private set; }

    public static StoredFile Create(string storageKey, string? name, FileType type, long size, string sha256, long uploadedByUserId, DateTimeOffset now) => new()
    {
        StorageKey = storageKey,
        OriginalName = CleanName(name, type),
        Type = type,
        Size = size,
        Sha256 = sha256,
        UploadedByUserId = uploadedByUserId,
        UploadedAt = now,
    };

    /// <summary>A record of <paramref name="tenantId"/>, or a central one when null, takes the file. Once only: a file
    /// has one owner.</summary>
    public void Link(long? tenantId, DateTimeOffset now)
    {
        if (LinkedAt is not null)
        {
            throw new InvalidOperationException("The file belongs to a record already.");
        }

        TenantId = tenantId;
        LinkedAt = now;
    }

    /// <summary>The last part of a path, without control characters and invisible direction marks that can disguise an
    /// extension (the joiners Persian words need stay), with the extension of the content's real type.</summary>
    public static string CleanName(string? name, FileType type)
    {
        var text = new StringBuilder();
        foreach (var c in (name ?? "").Split('/', '\\')[^1])
        {
            if (c is ZeroWidthNonJoiner or ZeroWidthJoiner
                || CharUnicodeInfo.GetUnicodeCategory(c) is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))
            {
                text.Append(c);
            }
        }

        var stem = PersianText.Clean(text.ToString()) ?? "";
        var dot = stem.LastIndexOf('.');
        if (dot >= 0 && stem.Length - dot is > 1 and <= 6 && stem[(dot + 1)..].All(char.IsAsciiLetterOrDigit))
        {
            stem = stem[..dot];
        }

        var extension = type.Extension();
        var room = NameMaxLength - extension.Length;
        if (stem.Length > room)
        {
            stem = stem[..(char.IsHighSurrogate(stem[room - 1]) ? room - 1 : room)];
        }

        stem = stem.Trim(' ', '.');
        return (stem.Length == 0 ? "file" : stem) + extension;
    }
}
