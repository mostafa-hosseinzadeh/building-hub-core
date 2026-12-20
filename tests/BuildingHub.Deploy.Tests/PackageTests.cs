using System.IO.Compression;

namespace BuildingHub.Deploy.Tests;

public sealed class PackageTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("bh-package-tests-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void A_package_never_carries_the_sites_own_files()
    {
        using var package = Package.Open(TestPackages.Build(_folder, "2.0.0", new Dictionary<string, string>
        {
            ["App_Data/logs/.keep"] = "",
            ["appsettings.Production.json"] = "{}",
            ["APP_OFFLINE.HTM"] = "offline",
            ["wwwroot/index.html"] = "index",
        }));

        Assert.Equal("2.0.0", package.Version);
        Assert.Equal(
            ["BuildingHub.Api.dll", Package.VersionFile, "web.config", "wwwroot/index.html"],
            package.Files.Keys.Order(StringComparer.Ordinal));
        Assert.Matches("^[0-9a-f]{64}$", package.Files["web.config"].Sha256);
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("/etc/passwd")]
    [InlineData("wwwroot/../../x")]
    [InlineData("C:/Windows/x")]
    public void A_file_outside_the_site_root_is_refused(string name)
    {
        var path = TestPackages.Build(_folder, "2.0.0", new Dictionary<string, string>());
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            zip.CreateEntry(name);
        }

        Assert.Throws<DeployException>(() => Package.Open(path));
    }

    [Fact]
    public void A_zip_that_is_not_a_package_is_refused()
    {
        var path = Path.Combine(_folder, "other.zip");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            zip.CreateEntry("readme.txt");
        }

        var error = Assert.Throws<DeployException>(() => Package.Open(path));
        Assert.Contains("not a BuildingHub Windows package", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1.3.0", true)]
    [InlineData("1.3.0+0a1b2c", true)]
    [InlineData("1.3.0-rc.1", false)]
    [InlineData("1.3.01", false)]
    public void The_site_runs_a_version_when_its_release_number_matches(string reported, bool runs) =>
        Assert.Equal(runs, new SiteState(true, reported, "").Runs("1.3.0"));
}
