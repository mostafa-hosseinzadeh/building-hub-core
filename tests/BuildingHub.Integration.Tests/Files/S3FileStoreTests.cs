using Amazon.Runtime;
using Amazon.S3;
using BuildingHub.Infrastructure.Files;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace BuildingHub.Integration.Tests.Files;

/// <summary>The S3 store against a real S3-compatible server that checks request signatures (R-0017 FR-3).</summary>
public sealed class S3FileStoreTests : IAsyncLifetime
{
    private const string AccessKey = "test-access";
    private const string SecretKey = "test-secret-only";

    private readonly IContainer _server = new ContainerBuilder("chrislusf/seaweedfs:4.59")
        .WithCommand("mini", "-dir=/data", "-bucket=files")
        .WithEnvironment("AWS_ACCESS_KEY_ID", AccessKey)
        .WithEnvironment("AWS_SECRET_ACCESS_KEY", SecretKey)
        .WithPortBinding(8333, assignRandomHostPort: true)
        .Build();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _server.StartAsync();

        // The bucket is made a moment after the port opens.
        using var client = new AmazonS3Client(new BasicAWSCredentials(AccessKey, SecretKey), new AmazonS3Config { ServiceURL = Url, ForcePathStyle = true, MaxErrorRetry = 0 });
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                if ((await client.ListBucketsAsync()).Buckets?.Any(b => b.BucketName == "files") == true)
                {
                    return;
                }
            }
            catch (Exception e) when (attempt < 60 && e is AmazonServiceException or HttpRequestException or IOException)
            {
            }

            Assert.True(attempt < 60, "The bucket did not appear.");
            await Task.Delay(500);
        }
    }

    public ValueTask DisposeAsync() => _server.DisposeAsync();

    [Fact]
    public async Task A_bucket_keeps_returns_and_deletes_content()
    {
        using var store = Store(SecretKey);
        var key = new string('b', 64);
        var content = new byte[300_000];
        Random.Shared.NextBytes(content);

        await store.SaveAsync(key, content, "image/png", Token);
        await using (var stream = await store.OpenAsync(key, Token))
        {
            var read = new MemoryStream();
            await stream.CopyToAsync(read, Token);
            Assert.Equal(content, read.ToArray());
        }

        await store.DeleteAsync(key, Token);
        await store.DeleteAsync(key, Token);
        await Assert.ThrowsAsync<FileNotFoundException>(() => store.OpenAsync(key, Token));
    }

    [Fact]
    public async Task A_wrong_key_is_an_error_and_not_a_missing_file()
    {
        using var store = Store("wrong-secret");

        await Assert.ThrowsAsync<AmazonS3Exception>(() => store.SaveAsync(new string('c', 64), "x"u8.ToArray(), "image/png", Token));
    }

    private string Url => $"http://{_server.Hostname}:{_server.GetMappedPublicPort(8333)}";

    private S3FileStore Store(string secret) => new(new S3Settings(Url, "us-east-1", "files", AccessKey, secret, ForcePathStyle: true));
}
