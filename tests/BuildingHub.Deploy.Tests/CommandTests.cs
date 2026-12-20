using System.Net;
using System.Net.Sockets;
using System.Text;

namespace BuildingHub.Deploy.Tests;

/// <summary>The command line and the protection of the password (R-0022 FR-9, AC-7, risk K22).</summary>
public sealed class CommandTests : IDisposable
{
    private const string Secret = "Pa55-only-for-this-test";

    private readonly string _folder = Directory.CreateTempSubdirectory("bh-command-tests-").FullName;
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();

    public void Dispose()
    {
        _output.Dispose();
        _error.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private string SiteFile(string url = "https://site.example/", int port = 21)
    {
        var path = Path.Combine(_folder, "site.json");
        File.WriteAllText(path, $$"""
            {
              // comments are allowed
              "host": "127.0.0.1", "port": {{port}}, "user": "deploy", "url": "{{url}}",
            }
            """);
        return path;
    }

    private Task<int> Run(Func<SiteSettings, string, IDeployTransport> transport, params string[] args) =>
        new DeployCommand(_output, _error, () => Secret, transport, _ => new ScriptedProbe(_ => new SiteState(true, "1.0.0", "ready")), TimeProvider.System)
            .RunAsync(args, TestContext.Current.CancellationToken);

    private static IDeployTransport NoTransport(SiteSettings site, string password) => throw new InvalidOperationException("not used");

    [Fact]
    public async Task The_password_is_never_taken_from_the_command_line()
    {
        Assert.Equal(2, await Run(NoTransport, "deploy", "--package", "x.zip", "--site", SiteFile(), "--password", Secret));
        Assert.Contains("never taken from the command line", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_password_nothing_is_tried()
    {
        var command = new DeployCommand(_output, _error, () => null, NoTransport, _ => throw new InvalidOperationException(), TimeProvider.System);

        Assert.Equal(2, await command.RunAsync(["deploy", "--package", "x.zip", "--site", SiteFile()], TestContext.Current.CancellationToken));
        Assert.Contains(DeployCommand.PasswordVariable, _error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http://site.example/")]
    [InlineData("ftp://site.example/")]
    public async Task The_site_address_must_be_https(string url)
    {
        Assert.Equal(2, await Run(NoTransport, "deploy", "--package", "x.zip", "--site", SiteFile(url)));
        Assert.Contains("https://", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_deployment_runs_through_the_command_and_a_failure_exits_with_one()
    {
        var package = TestPackages.Build(_folder, "1.0.0", new Dictionary<string, string> { ["a.txt"] = "a" });
        var site = new MemoryTransport();

        Assert.Equal(0, await Run((_, _) => site, "deploy", "--package", package, "--site", SiteFile()));

        site.Files.Remove(SitePaths.Manifest);
        site.FailAfterChanges = site.Log.Count + 1;
        Assert.Equal(1, await Run((_, _) => site, "deploy", "--package", package, "--site", SiteFile()));
        Assert.Contains("Deployment failed: Connection lost", _error.ToString(), StringComparison.Ordinal);
        Assert.Contains("run the tool again", _error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, _output.ToString() + _error, StringComparison.Ordinal);
    }

    /// <summary>A host without TLS: the tool asks for it first and stops when refused, before user name or password.</summary>
    [Fact]
    public async Task A_host_without_FTPS_never_receives_the_user_name_or_password()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var received = new List<string>();
        var server = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII);
            await using var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };
            await writer.WriteLineAsync("220 Plain FTP only".AsMemory(), TestContext.Current.CancellationToken);
            while (await reader.ReadLineAsync(TestContext.Current.CancellationToken) is { } line)
            {
                lock (received)
                {
                    received.Add(line);
                }

                var reply = line.StartsWith("AUTH", StringComparison.OrdinalIgnoreCase)
                    ? "500 AUTH not understood"
                    : "530 Please login with USER and PASS";
                await writer.WriteLineAsync(reply.AsMemory(), TestContext.Current.CancellationToken);
            }
        }, TestContext.Current.CancellationToken);
        var package = TestPackages.Build(_folder, "1.0.0", new Dictionary<string, string>());

        var exit = await Run((site, password) => new FtpsTransport(site, password), "deploy", "--package", package, "--site", SiteFile(port: port));

        Assert.Equal(1, exit);
        Assert.Contains("does not offer FTPS", _error.ToString(), StringComparison.Ordinal);
        listener.Stop();
        await Task.WhenAny(server, Task.Delay(2000, TestContext.Current.CancellationToken));
        lock (received)
        {
            Assert.Contains(received, line => line.StartsWith("AUTH TLS", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(received, line => line.StartsWith("USER", StringComparison.OrdinalIgnoreCase) || line.Contains(Secret, StringComparison.Ordinal));
        }
    }
}
