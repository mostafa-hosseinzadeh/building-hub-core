using BuildingHub.Infrastructure.Files;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace BuildingHub.Infrastructure.Tests.Files;

/// <summary>The folder store and the storage settings (R-0017 FR-3).</summary>
public sealed class FileStorageTests : IDisposable
{
    private static readonly string Key = new('a', 64);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "buildinghub-tests", Guid.NewGuid().ToString("N"));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task A_folder_keeps_returns_and_deletes_content()
    {
        var store = new LocalFileStore(_root);
        await store.SaveAsync(Key, "content"u8.ToArray(), "application/pdf", Token);

        await using (var stream = await store.OpenAsync(Key, Token))
        using (var reader = new StreamReader(stream))
        {
            Assert.Equal("content", await reader.ReadToEndAsync(Token));
        }

        Assert.Equal([Path.Combine(_root, "aa", Key)], Directory.GetFiles(_root, "*", SearchOption.AllDirectories));
        await store.DeleteAsync(Key, Token);
        await store.DeleteAsync(Key, Token);
        await Assert.ThrowsAsync<FileNotFoundException>(() => store.OpenAsync(Key, Token));
    }

    [Theory]
    [InlineData("../../etc/passwd")]
    [InlineData("")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public async Task Only_a_storage_key_becomes_a_path(string key) =>
        await Assert.ThrowsAsync<ArgumentException>(() => new LocalFileStore(_root).OpenAsync(key, Token));

    [Fact]
    public void The_folder_follows_the_hosting_profile_unless_it_is_given()
    {
        Assert.Equal(Path.GetFullPath("/data/files"), Read([]).LocalPath);
        Assert.Equal(Path.Combine(_root, "App_Data", "files"), Read(new() { ["Hosting:Profile"] = "SharedHosting" }).LocalPath);
        Assert.Equal(Path.Combine(_root, "mine"), Read(new() { ["FileStorage:LocalPath"] = "mine" }).LocalPath);
        Assert.Null(Read([]).S3);
    }

    [Fact]
    public void S3_needs_its_bucket_and_keys()
    {
        var settings = new Dictionary<string, string?>
        {
            ["FileStorage:Provider"] = "S3",
            ["FileStorage:S3:ServiceUrl"] = "https://storage.example.org",
            ["FileStorage:S3:Bucket"] = "files",
            ["FileStorage:S3:AccessKey"] = "key",
        };
        Assert.Contains("FileStorage__S3__SecretKey", Assert.Throws<InvalidOperationException>(() => Read(settings)).Message, StringComparison.Ordinal);

        settings["FileStorage:S3:SecretKey"] = "secret";
        Assert.Equal(new S3Settings("https://storage.example.org", "us-east-1", "files", "key", "secret", true), Read(settings).S3);

        settings["FileStorage:S3:ServiceUrl"] = "ftp://storage.example.org";
        Assert.Throws<InvalidOperationException>(() => Read(settings));
    }

    private FileStorageOptions Read(Dictionary<string, string?> settings) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(settings).Build(), new Host(_root));

    private sealed class Host(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";

        public string ApplicationName { get; set; } = "Tests";

        public string ContentRootPath { get; set; } = root;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
