using BuildingHub.Application.Files;
using BuildingHub.Domain.Files;

namespace BuildingHub.Infrastructure.Files;

/// <summary>Files in a folder: a mounted volume, or <c>App_Data/files</c> on shared hosting, which IIS never serves
/// (R-0017 FR-3). Each file lies in a subfolder named by the first two digits of its key, so no folder grows
/// too large.</summary>
public sealed class LocalFileStore(string root) : IFileStore
{
    public async Task SaveAsync(string key, ReadOnlyMemory<byte> content, string contentType, CancellationToken cancellationToken)
    {
        var path = PathOf(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Written under another name first, so a file under its own name is always complete.
        var partial = path + ".partial";
        try
        {
            await using (var stream = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await stream.WriteAsync(content, cancellationToken);
                stream.Flush(flushToDisk: true);
            }

            File.Move(partial, path);
        }
        catch
        {
            File.Delete(partial);
            throw;
        }
    }

    public Task<Stream> OpenAsync(string key, CancellationToken cancellationToken)
    {
        var path = PathOf(key);
        return File.Exists(path)
            ? Task.FromResult<Stream>(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true))
            : throw new FileNotFoundException("The content of a stored file is missing.", key);
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        var path = PathOf(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    /// <summary>Only a key this application made becomes a path.</summary>
    private string PathOf(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length != StoredFile.StorageKeyLength || !key.All(char.IsAsciiHexDigitLower))
        {
            throw new ArgumentException("Not a storage key.", nameof(key));
        }

        return Path.Combine(root, key[..2], key);
    }
}
