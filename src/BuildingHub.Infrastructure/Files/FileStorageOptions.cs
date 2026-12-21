using BuildingHub.Infrastructure.Jobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace BuildingHub.Infrastructure.Files;

/// <summary>Where files are kept (<c>FileStorage:Provider</c>, R-0017 FR-3).</summary>
public enum FileStorageProvider
{
    Local,
    S3,
}

/// <summary>An S3-compatible bucket. Without <c>ServiceUrl</c> it is Amazon's own, in <c>Region</c>.</summary>
public sealed record S3Settings(string? ServiceUrl, string Region, string Bucket, string AccessKey, string SecretKey, bool ForcePathStyle);

/// <summary>The file storage settings, read once at start-up; a missing one stops the app there (CONF rules).</summary>
public sealed class FileStorageOptions
{
    public const string Section = "FileStorage";

    public FileStorageOptions(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        var section = configuration.GetSection(Section);
        var shared = configuration.GetValue("Hosting:Profile", HostingProfile.Container) == HostingProfile.SharedHosting;
        var path = section["LocalPath"] is { Length: > 0 } given ? given : shared ? Path.Combine("App_Data", "files") : "/data/files";

        // A relative path is under the application's folder, whatever folder the process started in.
        LocalPath = Path.GetFullPath(path, environment.ContentRootPath);
        if (section.GetValue("Provider", FileStorageProvider.Local) == FileStorageProvider.S3)
        {
            var s3 = section.GetSection("S3");
            var url = s3["ServiceUrl"] is { Length: > 0 } text ? text : null;
            if (url is not null && !(Uri.TryCreate(url, UriKind.Absolute, out var parsed) && parsed.Scheme is "http" or "https"))
            {
                throw new InvalidOperationException($"{Section}:S3:ServiceUrl is not an http or https address.");
            }

            S3 = new S3Settings(url, s3["Region"] is { Length: > 0 } region ? region : "us-east-1", Required(s3, "Bucket"), Required(s3, "AccessKey"), Required(s3, "SecretKey"), s3.GetValue("ForcePathStyle", url is not null));
        }
    }

    /// <summary>The folder of the <see cref="FileStorageProvider.Local"/> provider.</summary>
    public string LocalPath { get; }

    /// <summary>The bucket of the <see cref="FileStorageProvider.S3"/> provider; null when files are in a folder.</summary>
    public S3Settings? S3 { get; }

    private static string Required(IConfigurationSection s3, string key) =>
        s3[key] is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"{Section}:S3:{key} is required when {Section}:Provider is S3 (environment variable {Section}__S3__{key}).");
}
