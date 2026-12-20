namespace BuildingHub.Deploy;

/// <summary>
/// The command line: <c>buildinghub-deploy deploy --package &lt;zip&gt; --site &lt;site.json&gt; [--dry-run] [--all]</c>.
/// Exit codes: 0 done, 1 the deployment failed, 2 wrong arguments or settings.
/// </summary>
internal sealed class DeployCommand(
    TextWriter output,
    TextWriter error,
    Func<string?> password,
    Func<SiteSettings, string, IDeployTransport> transport,
    Func<SiteSettings, ISiteProbe> probe,
    TimeProvider time)
{
    public const string PasswordVariable = "BUILDINGHUB_DEPLOY_PASSWORD";

    public const string Usage = """
        Deploys a BuildingHub Windows package to a shared host over FTPS (R-0022, deploy/windows/README.md).

        Usage: buildinghub-deploy deploy --package <buildinghub-x.y.z-win-x64.zip> --site <site.json> [--dry-run] [--all]

          --package   the Windows package to deploy; an earlier one rolls back
          --site      the site file: host, port, user, remoteRoot, url, certificateSha256
          --dry-run   connect and list what would change, change nothing
          --all       upload every file, not only those that changed

        The password comes from BUILDINGHUB_DEPLOY_PASSWORD or a prompt, never from the command line.
        """;

    public async Task<int> RunAsync(string[] args, CancellationToken cancellationToken)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            output.WriteLine(Usage);
            return args.Length == 0 ? 2 : 0;
        }

        string? packagePath = null, sitePath = null;
        bool dryRun = false, all = false;
        if (args[0] != "deploy")
        {
            return Fail($"Unknown command {args[0]}.");
        }

        for (var i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--package" when i + 1 < args.Length: packagePath = args[++i]; break;
                case "--site" when i + 1 < args.Length: sitePath = args[++i]; break;
                case "--dry-run": dryRun = true; break;
                case "--all": all = true; break;
                case "--password":
                    return Fail("The password is never taken from the command line; set BUILDINGHUB_DEPLOY_PASSWORD or answer the prompt.");
                default: return Fail($"Unknown or incomplete option {args[i]}.");
            }
        }

        if (packagePath is null || sitePath is null)
        {
            return Fail("--package and --site are required.");
        }

        SiteSettings site;
        try
        {
            site = SiteSettings.Load(sitePath);
        }
        catch (DeployException e)
        {
            return Fail(e.Message);
        }

        var secret = password();
        if (string.IsNullOrEmpty(secret))
        {
            return Fail($"No password: set {PasswordVariable} or run the tool in a terminal to be asked for it.");
        }

        try
        {
            using var package = Package.Open(packagePath);
            await using var files = transport(site, secret);
            var deployer = new Deployer(files, probe(site), output, time, new DeployOptions(
                dryRun, all, TimeSpan.FromSeconds(site.OfflineWaitSeconds), TimeSpan.FromSeconds(site.ReadyTimeoutSeconds)));
            return await deployer.RunAsync(package, cancellationToken) ? 0 : 1;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            error.WriteLine("Stopped. If the site shows the update page, run the tool again to finish.");
            return 1;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            error.WriteLine($"Deployment failed: {e.Message}");
            error.WriteLine("If the site shows the update page, fix the cause and run the tool again: it continues where it stopped.");
            return 1;
        }
    }

    private int Fail(string message)
    {
        error.WriteLine(message);
        error.WriteLine("Run buildinghub-deploy --help for usage.");
        return 2;
    }
}
