using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace BuildingHub.Deploy;

/// <summary>A file of the package: its site path and SHA-256 (lowercase hex).</summary>
internal sealed record PackageFile(string Path, string Sha256, long Length);

/// <summary>
/// A Windows package, <c>buildinghub-&lt;version&gt;-win-x64.zip</c> from <c>build/package-windows.sh</c>. Its
/// <c>App_Data</c> entries and anything else protected (<see cref="SitePaths.IsProtected"/>) are left out.
/// </summary>
internal sealed class Package : IDisposable
{
    public const string VersionFile = "BuildingHub.package.json";

    private readonly ZipArchive _zip;
    private readonly Dictionary<string, ZipArchiveEntry> _entries;

    private Package(ZipArchive zip, Dictionary<string, ZipArchiveEntry> entries, Dictionary<string, PackageFile> files, string version)
    {
        _zip = zip;
        _entries = entries;
        Files = files;
        Version = version;
    }

    public string Version { get; }

    public IReadOnlyDictionary<string, PackageFile> Files { get; }

    public static Package Open(string path)
    {
        ZipArchive zip;
        try
        {
            zip = ZipFile.OpenRead(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            throw new DeployException($"Cannot open the package {path}: {e.Message}", e);
        }

        try
        {
            var entries = new Dictionary<string, ZipArchiveEntry>(SitePaths.Comparer);
            var files = new Dictionary<string, PackageFile>(SitePaths.Comparer);
            foreach (var entry in zip.Entries.Where(e => !e.FullName.EndsWith('/')))
            {
                var site = SitePaths.Normalize(entry.FullName);
                if (SitePaths.IsProtected(site))
                {
                    continue;
                }

                using var content = entry.Open();
                entries[site] = entry;
                files[site] = new PackageFile(site, Convert.ToHexStringLower(SHA256.HashData(content)), entry.Length);
            }

            foreach (var required in new[] { VersionFile, "BuildingHub.Api.dll", "web.config" })
            {
                if (!files.ContainsKey(required))
                {
                    throw new DeployException($"{path} is not a BuildingHub Windows package: it has no {required}.");
                }
            }

            string? version;
            using (var stream = entries[VersionFile].Open())
            {
                version = JsonDocument.Parse(stream).RootElement.GetProperty("version").GetString();
            }

            if (string.IsNullOrWhiteSpace(version))
            {
                throw new DeployException($"{VersionFile} in the package names no version.");
            }

            return new Package(zip, entries, files, version);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidDataException)
        {
            zip.Dispose();
            throw new DeployException($"The package {path} is damaged: {e.Message}", e);
        }
        catch
        {
            zip.Dispose();
            throw;
        }
    }

    public Stream OpenFile(string path) => _entries[path].Open();

    public void Dispose() => _zip.Dispose();
}
