using System.IO.Compression;
using System.Text;

namespace BuildingHub.Deploy.Tests;

/// <summary>Small Windows packages for tests: the files every package has, plus the given ones.</summary>
internal static class TestPackages
{
    public static string Build(string folder, string version, IReadOnlyDictionary<string, string> files)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"buildinghub-{version}-win-x64.zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        var all = new Dictionary<string, string>(files)
        {
            [Package.VersionFile] = $$"""{"version":"{{version}}"}""",
            ["web.config"] = "<configuration />",
            ["BuildingHub.Api.dll"] = $"api {version}",
        };
        foreach (var (name, content) in all)
        {
            using var entry = zip.CreateEntry(name).Open();
            entry.Write(Encoding.UTF8.GetBytes(content));
        }

        return path;
    }

    public static string Text(byte[] bytes) => Encoding.UTF8.GetString(bytes);
}

/// <summary>A site held in memory; can fail after a number of changes, as a lost connection does.</summary>
internal sealed class MemoryTransport : IDeployTransport
{
    public Dictionary<string, byte[]> Files { get; } = new(SitePaths.Comparer);

    /// <summary>Every change, in order, with whether the offline page was on the site at that moment.</summary>
    public List<(string Operation, string Path, bool Offline)> Log { get; } = [];

    public int? FailAfterChanges { get; set; }

    public Task ConnectAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<byte[]?> ReadFileAsync(string path, CancellationToken cancellationToken) =>
        Task.FromResult(Files.TryGetValue(path, out var content) ? content : null);

    public async Task UploadAsync(string path, Stream content, CancellationToken cancellationToken)
    {
        Change("upload", path);
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        Files[path] = copy.ToArray();
    }

    public Task MoveAsync(string from, string to, CancellationToken cancellationToken)
    {
        Change("move", to);
        Files[to] = Files[from];
        Files.Remove(from);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string path, CancellationToken cancellationToken)
    {
        Change("delete", path);
        Files.Remove(path);
        return Task.CompletedTask;
    }

    private void Change(string operation, string path)
    {
        if (FailAfterChanges is { } limit && Log.Count >= limit)
        {
            throw new IOException("Connection lost (test).");
        }

        Log.Add((operation, path, Files.ContainsKey(SitePaths.Offline)));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>Watches the changes another transport makes, and can make it fail after a number of them.</summary>
internal sealed class WatchingTransport(IDeployTransport inner, Action<string, string> beforeChange) : IDeployTransport
{
    public int Changes { get; private set; }

    public int? FailAfterChanges { get; set; }

    public Task ConnectAsync(CancellationToken cancellationToken) => inner.ConnectAsync(cancellationToken);

    public Task<byte[]?> ReadFileAsync(string path, CancellationToken cancellationToken) => inner.ReadFileAsync(path, cancellationToken);

    public Task UploadAsync(string path, Stream content, CancellationToken cancellationToken)
    {
        Change("upload", path);
        return inner.UploadAsync(path, content, cancellationToken);
    }

    public Task MoveAsync(string from, string to, CancellationToken cancellationToken)
    {
        Change("move", to);
        return inner.MoveAsync(from, to, cancellationToken);
    }

    public Task DeleteAsync(string path, CancellationToken cancellationToken)
    {
        Change("delete", path);
        return inner.DeleteAsync(path, cancellationToken);
    }

    private void Change(string operation, string path)
    {
        if (FailAfterChanges is { } limit && Changes >= limit)
        {
            throw new IOException("Connection lost (test).");
        }

        Changes++;
        beforeChange(operation, path);
    }

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}

/// <summary>A site that answers what the test says.</summary>
internal sealed class ScriptedProbe(Func<int, SiteState> answer) : ISiteProbe
{
    public int Calls { get; private set; }

    public Task<SiteState> ProbeAsync(CancellationToken cancellationToken) => Task.FromResult(answer(++Calls));
}
