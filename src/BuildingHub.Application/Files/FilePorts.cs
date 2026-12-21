using BuildingHub.Domain.Common;
using BuildingHub.Domain.Files;

namespace BuildingHub.Application.Files;

/// <summary>Where the content of files is kept (R-0017 FR-3): a folder or S3-compatible storage, chosen by
/// configuration. Keys are <see cref="StoredFile.StorageKey"/>.</summary>
public interface IFileStore
{
    Task SaveAsync(string key, ReadOnlyMemory<byte> content, string contentType, CancellationToken cancellationToken);

    /// <summary>The content, which the caller disposes. Throws <see cref="FileNotFoundException"/> when it is missing:
    /// a recorded file without content is a loss of data, not an answer.</summary>
    Task<Stream> OpenAsync(string key, CancellationToken cancellationToken);

    /// <summary>Deletes the content; one that is gone already is no error.</summary>
    Task DeleteAsync(string key, CancellationToken cancellationToken);
}

/// <summary>Decodes an uploaded image and encodes it again in the same format, upright and without any metadata, so
/// that neither a location nor a malformed payload is stored (R-0017 FR-2).</summary>
public interface IImageCleaner
{
    Task<Result<byte[]>> CleanAsync(byte[] content, FileType type, CancellationToken cancellationToken);
}
