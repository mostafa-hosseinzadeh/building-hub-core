namespace BuildingHub.Deploy;

/// <summary>
/// How files reach the site (plan section 3): FTPS now, Web Deploy perhaps later. Paths are relative to the site root
/// with forward slashes.
/// </summary>
internal interface IDeployTransport : IAsyncDisposable
{
    Task ConnectAsync(CancellationToken cancellationToken);

    /// <summary>The file's content, or null when there is none.</summary>
    Task<byte[]?> ReadFileAsync(string path, CancellationToken cancellationToken);

    /// <summary>Writes the file, creating its folders, replacing any file of that name.</summary>
    Task UploadAsync(string path, Stream content, CancellationToken cancellationToken);

    /// <summary>Renames <paramref name="from"/> to <paramref name="to"/>, replacing <paramref name="to"/>.</summary>
    Task MoveAsync(string from, string to, CancellationToken cancellationToken);

    /// <summary>Deletes the file; a file that is not there is no error.</summary>
    Task DeleteAsync(string path, CancellationToken cancellationToken);
}
