using System.Security.Cryptography;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

[assembly: AssemblyFixture(typeof(BuildingHub.Deploy.Tests.FtpsServer))]

namespace BuildingHub.Deploy.Tests;

/// <summary>
/// An FTPS server (pure-ftpd, TLS required, self-signed certificate) whose files are a folder of the test machine,
/// so tests see the site as IIS would. Passive data ports are bound to the same host ports.
/// </summary>
public sealed class FtpsServer : IAsyncLifetime
{
    public const string User = "deploy";
    public const string Password = "Ftps-check-only-9";
    private const string Image = "stilliard/pure-ftpd@sha256:7de4f91505b614581c704d0870c971eaabced9084685676849d9466dff17c77d";
    private const string Home = "/home/ftpusers/deploy";

    private IContainer? _container;

    public string Root { get; } = Directory.CreateTempSubdirectory("bh-ftps-").FullName;

    public int Port { get; private set; }

    /// <summary>SHA-256 of the server's certificate, as the site file pins it.</summary>
    public string Fingerprint { get; private set; } = "";

    public async ValueTask InitializeAsync()
    {
        var (uid, gid) = Ids();
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Root, (UnixFileMode)0b111_101_101); // 0755: temporary folders start as 0700
        }
        var builder = new ContainerBuilder(Image)
            .WithEnvironment("PUBLICHOST", "127.0.0.1")
            .WithEnvironment("FTP_USER_NAME", User)
            .WithEnvironment("FTP_USER_PASS", Password)
            .WithEnvironment("FTP_USER_HOME", Home)
            .WithEnvironment("FTP_USER_UID", uid)
            .WithEnvironment("FTP_USER_GID", gid)
            .WithEnvironment("FTP_PASSIVE_PORTS", "30000:30009")
            .WithEnvironment("ADDED_FLAGS", "--tls=2")
            .WithEnvironment("TLS_CN", "localhost")
            .WithEnvironment("TLS_ORG", "BuildingHub tests")
            .WithEnvironment("TLS_C", "IR")
            .WithEnvironment("TLS_USE_DSAPRAM", "true")
            .WithBindMount(Root, Home)
            .WithPortBinding(21, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Starting Pure-FTPd").UntilInternalTcpPortIsAvailable(21));
        for (var port = 30000; port <= 30009; port++)
        {
            builder = builder.WithPortBinding(port, port);
        }

        _container = builder.Build();
        await _container.StartAsync();
        Port = _container.GetMappedPublicPort(21);
        var pem = System.Text.Encoding.ASCII.GetString(await _container.ReadFileAsync("/etc/ssl/private/pure-ftpd.pem"));
        const string begin = "-----BEGIN CERTIFICATE-----", end = "-----END CERTIFICATE-----";
        var start = pem.IndexOf(begin, StringComparison.Ordinal) + begin.Length;
        var der = Convert.FromBase64String(pem[start..pem.IndexOf(end, start, StringComparison.Ordinal)]);
        Fingerprint = Convert.ToHexString(SHA256.HashData(der));
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }

        Directory.Delete(Root, recursive: true);
    }

    /// <summary>The test's own user and group, so files written through FTP belong to it.</summary>
    private static (string Uid, string Gid) Ids()
    {
        var status = File.ReadAllLines("/proc/self/status");
        string Field(string name) => status.First(l => l.StartsWith(name, StringComparison.Ordinal)).Split('\t', StringSplitOptions.RemoveEmptyEntries)[1];
        return (Field("Uid:"), Field("Gid:"));
    }
}
