namespace BuildingHub.Deploy.Tests;

/// <summary>R-0022 AC-6 and AC-7 against a real FTPS server and a stub site (plan step 1.8). Needs Docker.</summary>
[Trait("Needs", "Docker")]
public sealed class FtpsDeployTests(FtpsServer server) : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("bh-ftps-tests-").FullName;
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();

    public void Dispose()
    {
        _output.Dispose();
        _error.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /// <summary>A site folder of its own on the server, and the site file that points to it.</summary>
    private (string Folder, string SiteFile) NewSite(string name, Uri url, string? fingerprint = "pinned")
    {
        var folder = Path.Combine(server.Root, name);
        Directory.CreateDirectory(folder);
        var siteFile = Path.Combine(_folder, $"{name}.json");
        var pin = fingerprint == "pinned" ? server.Fingerprint : fingerprint;
        File.WriteAllText(siteFile, $$"""
            {
              "host": "127.0.0.1", "port": {{server.Port}}, "user": "{{FtpsServer.User}}",
              "remoteRoot": "/{{name}}", "url": "{{url}}",
              {{(pin is null ? "" : $"\"certificateSha256\": \"{pin}\",")}}
              "offlineWaitSeconds": 0, "readyTimeoutSeconds": 20
            }
            """);
        return (folder, siteFile);
    }

    private Task<int> Deploy(string package, string siteFile, string password = FtpsServer.Password, Func<IDeployTransport, IDeployTransport>? wrap = null) =>
        new DeployCommand(
                _output,
                _error,
                () => password,
                (site, secret) => (wrap ?? (t => t))(new FtpsTransport(site, secret)),
                site => new HttpSiteProbe(site.Url, Http),
                TimeProvider.System)
            .RunAsync(["deploy", "--package", package, "--site", siteFile], TestContext.Current.CancellationToken);

    private void Succeeded(int exit) => Assert.True(exit == 0, $"{_output}\n{_error}");

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

    private string Package(string version, Dictionary<string, string> files) =>
        TestPackages.Build(Path.Combine(_folder, version), version, files);

    [Fact]
    public async Task An_upgrade_over_FTPS_keeps_the_sites_files_and_ends_when_the_new_version_is_ready()
    {
        using var stub = new StubSite(Path.Combine(server.Root, "upgrade"));
        var (folder, siteFile) = NewSite("upgrade", stub.Url);
        var v1 = Package("1.0.0", new() { ["wwwroot/index.html"] = "one", ["wwwroot/old.js"] = "old", ["Same.dll"] = "same" });
        var v2 = Package("1.1.0", new() { ["wwwroot/index.html"] = "two", ["wwwroot/sub/new.js"] = "new", ["Same.dll"] = "same" });
        Succeeded(await Deploy(v1, siteFile));
        Directory.CreateDirectory(Path.Combine(folder, "App_Data", "logs"));
        await File.WriteAllTextAsync(Path.Combine(folder, "App_Data", "logs", "app.log"), "log", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(folder, "appsettings.Production.json"), "{\"kept\":true}", TestContext.Current.CancellationToken);

        var offlineDuringChanges = new List<(string, bool)>();
        var exit = await Deploy(v2, siteFile, wrap: inner => new WatchingTransport(inner, (operation, path) =>
        {
            if (operation != "upload")
            {
                offlineDuringChanges.Add((path, File.Exists(Path.Combine(folder, "app_offline.htm"))));
            }
        }));

        Succeeded(exit);
        Assert.Equal("two", await File.ReadAllTextAsync(Path.Combine(folder, "wwwroot", "index.html"), TestContext.Current.CancellationToken));
        Assert.True(File.Exists(Path.Combine(folder, "wwwroot", "sub", "new.js")));
        Assert.False(File.Exists(Path.Combine(folder, "wwwroot", "old.js")));
        Assert.False(File.Exists(Path.Combine(folder, "app_offline.htm")));
        Assert.Equal("log", await File.ReadAllTextAsync(Path.Combine(folder, "App_Data", "logs", "app.log"), TestContext.Current.CancellationToken));
        Assert.Equal("{\"kept\":true}", await File.ReadAllTextAsync(Path.Combine(folder, "appsettings.Production.json"), TestContext.Current.CancellationToken));
        Assert.Empty(Directory.GetFiles(folder, "*" + SitePaths.UploadSuffix, SearchOption.AllDirectories));
        Assert.All(offlineDuringChanges.Where(c => c.Item1 != SitePaths.Offline), c => Assert.True(c.Item2, c.Item1));
        Assert.Contains("Done: the site runs 1.1.0+0abc and is ready.", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_connection_lost_halfway_leaves_the_update_page_and_a_second_run_completes()
    {
        using var stub = new StubSite(Path.Combine(server.Root, "resume"));
        var (folder, siteFile) = NewSite("resume", stub.Url);
        var v1 = Package("2.0.0", new() { ["a.txt"] = "a1", ["b.txt"] = "b1" });
        var v2 = Package("2.1.0", new() { ["a.txt"] = "a2", ["b.txt"] = "b2" });
        Succeeded(await Deploy(v1, siteFile));

        Assert.Equal(1, await Deploy(v2, siteFile, wrap: inner => new WatchingTransport(inner, (_, _) => { }) { FailAfterChanges = 6 }));
        Assert.True(File.Exists(Path.Combine(folder, "app_offline.htm")));
        Assert.Contains("run the tool again", _error.ToString(), StringComparison.Ordinal);

        Succeeded(await Deploy(v2, siteFile));
        Assert.Equal("a2", await File.ReadAllTextAsync(Path.Combine(folder, "a.txt"), TestContext.Current.CancellationToken));
        Assert.Equal("b2", await File.ReadAllTextAsync(Path.Combine(folder, "b.txt"), TestContext.Current.CancellationToken));
        Assert.False(File.Exists(Path.Combine(folder, "app_offline.htm")));
    }

    [Fact]
    public async Task A_wrong_password_stops_with_a_clear_message()
    {
        var (_, siteFile) = NewSite("password", new Uri("https://site.example/"));

        Assert.Equal(1, await Deploy(Package("3.0.0", []), siteFile, password: "wrong-password"));
        Assert.Contains("refused the login", _error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("00112233445566778899AABBCCDDEEFF00112233445566778899AABBCCDDEEFF")]
    public async Task A_certificate_that_fails_validation_stops_before_anything_is_sent(string? fingerprint)
    {
        var (folder, siteFile) = NewSite($"certificate-{fingerprint?[..4] ?? "none"}", new Uri("https://site.example/"), fingerprint);

        Assert.Equal(1, await Deploy(Package("3.0.0", []), siteFile));
        Assert.Contains("certificate failed validation", _error.ToString(), StringComparison.Ordinal);
        Assert.Empty(Directory.GetFileSystemEntries(folder));
    }
}
