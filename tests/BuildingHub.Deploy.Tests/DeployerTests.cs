using System.Text;

namespace BuildingHub.Deploy.Tests;

/// <summary>The deployment steps on a site in memory (R-0022 FR-9, AC-6, AC-7).</summary>
public sealed class DeployerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("bh-deploy-tests-").FullName;
    private readonly StringWriter _output = new();

    private static readonly DeployOptions Fast = new(false, false, TimeSpan.Zero, TimeSpan.FromSeconds(2))
    {
        ProbeInterval = TimeSpan.FromMilliseconds(5),
        RetryDelay = TimeSpan.Zero,
        Attempts = 2,
    };

    public void Dispose()
    {
        _output.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private Deployer Deployer(IDeployTransport transport, ISiteProbe probe, DeployOptions? options = null) =>
        new(transport, probe, _output, TimeProvider.System, options ?? Fast);

    private static ScriptedProbe Runs(string version) => new(_ => new SiteState(true, version + "+abc123", "ready"));

    private string Version1() => TestPackages.Build(Path.Combine(_folder, "1"), "1.0.0", new Dictionary<string, string>
    {
        ["wwwroot/index.html"] = "index 1",
        ["wwwroot/old.js"] = "old",
        ["BuildingHub.Domain.dll"] = "domain",
    });

    private string Version2() => TestPackages.Build(Path.Combine(_folder, "2"), "1.1.0", new Dictionary<string, string>
    {
        ["wwwroot/index.html"] = "index 2",
        ["wwwroot/new.js"] = "new",
        ["BuildingHub.Domain.dll"] = "domain",
        ["App_Data/logs/.keep"] = "",
    });

    [Fact]
    public async Task A_first_deployment_uploads_every_file_and_writes_the_manifest()
    {
        var site = new MemoryTransport();
        using var package = Package.Open(Version1());

        Assert.True(await Deployer(site, Runs("1.0.0")).RunAsync(package, TestContext.Current.CancellationToken));

        Assert.Equal("index 1", TestPackages.Text(site.Files["wwwroot/index.html"]));
        Assert.DoesNotContain(SitePaths.Offline, site.Files.Keys);
        Assert.DoesNotContain(site.Files.Keys, path => path.EndsWith(SitePaths.UploadSuffix, StringComparison.Ordinal));
        var manifest = DeployManifest.Parse(site.Files[SitePaths.Manifest])!;
        Assert.Equal("1.0.0", manifest.Version);
        Assert.Equal(package.Files.Keys.Order(), manifest.Files.Keys.Order());
    }

    /// <summary>AC-6.</summary>
    [Fact]
    public async Task An_upgrade_replaces_changed_files_behind_the_offline_page_and_keeps_the_sites_own_files()
    {
        var token = TestContext.Current.CancellationToken;
        var site = new MemoryTransport();
        using (var first = Package.Open(Version1()))
        {
            await Deployer(site, Runs("1.0.0")).RunAsync(first, token);
        }

        site.Files["App_Data/statements/s1.png"] = [1, 2, 3];
        site.Files[SitePaths.Settings] = Encoding.UTF8.GetBytes("""{"secret":"kept"}""");
        site.Log.Clear();
        using var package = Package.Open(Version2());
        var probe = new ScriptedProbe(call => call < 3
            ? new SiteState(call == 2, "1.0.0", "old version")
            : new SiteState(true, "1.1.0+def456", "ready"));

        Assert.True(await Deployer(site, probe).RunAsync(package, token));

        Assert.Equal("index 2", TestPackages.Text(site.Files["wwwroot/index.html"]));
        Assert.Equal("new", TestPackages.Text(site.Files["wwwroot/new.js"]));
        Assert.DoesNotContain("wwwroot/old.js", site.Files.Keys);
        Assert.Equal([1, 2, 3], site.Files["App_Data/statements/s1.png"]);
        Assert.Equal("""{"secret":"kept"}""", TestPackages.Text(site.Files[SitePaths.Settings]));
        Assert.DoesNotContain("App_Data/logs/.keep", site.Files.Keys);
        Assert.DoesNotContain(SitePaths.Offline, site.Files.Keys);
        Assert.Equal(3, probe.Calls);

        // Nothing replaced or deleted while the site was online; unchanged files not sent at all.
        Assert.All(site.Log.Where(e => e.Operation != "upload" && e.Path != SitePaths.Offline), e => Assert.True(e.Offline, e.Path));
        Assert.All(site.Log.Where(e => e.Operation == "upload" && e.Path != SitePaths.Offline), e => Assert.EndsWith(SitePaths.UploadSuffix, e.Path));
        Assert.DoesNotContain(site.Log, e => e.Path.StartsWith("BuildingHub.Domain.dll", StringComparison.Ordinal));
        Assert.DoesNotContain(site.Log, e => e.Path.StartsWith("App_Data/", StringComparison.Ordinal) && !e.Path.StartsWith(SitePaths.Manifest, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_dry_run_lists_the_changes_and_changes_nothing()
    {
        var token = TestContext.Current.CancellationToken;
        var site = new MemoryTransport();
        using (var first = Package.Open(Version1()))
        {
            await Deployer(site, Runs("1.0.0")).RunAsync(first, token);
        }

        site.Log.Clear();
        using var package = Package.Open(Version2());

        Assert.True(await Deployer(site, Runs("1.0.0"), Fast with { DryRun = true }).RunAsync(package, token));

        Assert.Empty(site.Log);
        var text = _output.ToString();
        Assert.Contains("  + wwwroot/new.js", text, StringComparison.Ordinal);
        Assert.Contains("  ~ wwwroot/index.html", text, StringComparison.Ordinal);
        Assert.Contains("  - wwwroot/old.js", text, StringComparison.Ordinal);
        Assert.Contains("Dry run", text, StringComparison.Ordinal);
    }

    /// <summary>AC-7: a connection lost halfway.</summary>
    [Fact]
    public async Task A_deployment_cut_off_halfway_leaves_the_site_offline_and_a_second_run_finishes_it()
    {
        var token = TestContext.Current.CancellationToken;
        var site = new MemoryTransport();
        using (var first = Package.Open(Version1()))
        {
            await Deployer(site, Runs("1.0.0")).RunAsync(first, token);
        }

        using var package = Package.Open(Version2());
        site.Log.Clear();
        site.FailAfterChanges = 6; // four temporary uploads, the offline page, one replacement

        await Assert.ThrowsAsync<IOException>(() => Deployer(site, Runs("1.1.0")).RunAsync(package, token));
        Assert.Contains(SitePaths.Offline, site.Files.Keys);
        Assert.Equal("1.0.0", DeployManifest.Parse(site.Files[SitePaths.Manifest])!.Version);

        site.FailAfterChanges = null;
        Assert.True(await Deployer(site, Runs("1.1.0")).RunAsync(package, token));
        Assert.Equal("index 2", TestPackages.Text(site.Files["wwwroot/index.html"]));
        Assert.DoesNotContain("wwwroot/old.js", site.Files.Keys);
        Assert.DoesNotContain(SitePaths.Offline, site.Files.Keys);
        Assert.DoesNotContain(site.Files.Keys, path => path.EndsWith(SitePaths.UploadSuffix, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Deploying_the_same_package_again_sends_nothing_and_checks_the_site()
    {
        var token = TestContext.Current.CancellationToken;
        var site = new MemoryTransport();
        using var package = Package.Open(Version1());
        await Deployer(site, Runs("1.0.0")).RunAsync(package, token);
        site.Log.Clear();

        Assert.True(await Deployer(site, Runs("1.0.0")).RunAsync(package, token));

        Assert.Equal([("delete", SitePaths.Offline, false)], site.Log);
    }

    [Fact]
    public async Task A_site_that_does_not_report_the_new_version_fails_the_deployment()
    {
        var site = new MemoryTransport();
        using var package = Package.Open(Version1());
        var probe = new ScriptedProbe(_ => new SiteState(false, null, "/health/ready answers 503"));

        Assert.False(await Deployer(site, probe, Fast with { ReadyTimeout = TimeSpan.FromMilliseconds(100) })
            .RunAsync(package, TestContext.Current.CancellationToken));

        Assert.Contains("did not report version 1.0.0", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Upload_all_sends_unchanged_files_too()
    {
        var token = TestContext.Current.CancellationToken;
        var site = new MemoryTransport();
        using var package = Package.Open(Version1());
        await Deployer(site, Runs("1.0.0")).RunAsync(package, token);
        site.Log.Clear();

        Assert.True(await Deployer(site, Runs("1.0.0"), Fast with { All = true }).RunAsync(package, token));

        Assert.Contains(site.Log, e => e == ("move", "BuildingHub.Domain.dll", true));
    }
}
