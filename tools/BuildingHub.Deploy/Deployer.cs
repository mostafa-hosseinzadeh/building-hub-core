using System.Reflection;

namespace BuildingHub.Deploy;

internal sealed record DeployOptions(bool DryRun, bool All, TimeSpan OfflineWait, TimeSpan ReadyTimeout)
{
    public TimeSpan ProbeInterval { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>Tries for a rename or delete: IIS may hold a file for a moment after the application stops.</summary>
    public int Attempts { get; init; } = 5;

    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(2);
}

/// <summary>
/// One deployment (R-0022 FR-9, AC-6, AC-7). Changed files go up under temporary names while the site still runs;
/// then, behind <c>app_offline.htm</c>, they replace the old ones, files the package no longer has are deleted and the
/// manifest is written; the offline page goes and the tool waits for the new version to report ready. A failure leaves
/// the offline page in place, and running the tool again finishes the job: until the manifest is written the site
/// still counts as the old version, so the same files are planned again.
/// </summary>
internal sealed class Deployer(IDeployTransport transport, ISiteProbe probe, TextWriter output, TimeProvider time, DeployOptions options)
{
    public async Task<bool> RunAsync(Package package, CancellationToken cancellationToken)
    {
        await transport.ConnectAsync(cancellationToken);
        var current = DeployManifest.Parse(await transport.ReadFileAsync(SitePaths.Manifest, cancellationToken));
        var plan = DeployPlan.Create(package, current, options.All);
        Describe(plan, package);
        if (options.DryRun)
        {
            output.WriteLine("Dry run: nothing changed on the site.");
            return true;
        }

        if (plan.ChangesFiles)
        {
            var uploads = plan.Uploads.ToList();
            for (var i = 0; i < uploads.Count; i++)
            {
                output.WriteLine($"Upload {i + 1}/{uploads.Count} {uploads[i]}");
                await using var content = package.OpenFile(uploads[i]);
                await transport.UploadAsync(uploads[i] + SitePaths.UploadSuffix, content, cancellationToken);
            }

            output.WriteLine("Site offline (app_offline.htm).");
            await using (var page = OfflinePage())
            {
                await transport.UploadAsync(SitePaths.Offline, page, cancellationToken);
            }

            await Task.Delay(options.OfflineWait, time, cancellationToken);
            foreach (var path in uploads)
            {
                await Retry($"replace {path}", () => transport.MoveAsync(path + SitePaths.UploadSuffix, path, cancellationToken), cancellationToken);
            }

            foreach (var path in plan.Removed)
            {
                output.WriteLine($"Delete {path}");
                await Retry($"delete {path}", () => transport.DeleteAsync(path, cancellationToken), cancellationToken);
            }

            var manifest = new DeployManifest(
                package.Version,
                time.GetUtcNow(),
                package.Files.Values.ToDictionary(f => f.Path, f => f.Sha256, SitePaths.Comparer));
            using (var bytes = new MemoryStream(manifest.ToBytes()))
            {
                await transport.UploadAsync(SitePaths.Manifest + SitePaths.UploadSuffix, bytes, cancellationToken);
            }

            await transport.MoveAsync(SitePaths.Manifest + SitePaths.UploadSuffix, SitePaths.Manifest, cancellationToken);
        }

        await Retry("remove app_offline.htm", () => transport.DeleteAsync(SitePaths.Offline, cancellationToken), cancellationToken);
        output.WriteLine($"Site online; waiting for version {package.Version} to report ready.");
        return await WaitForSiteAsync(package.Version, cancellationToken);
    }

    private void Describe(DeployPlan plan, Package package)
    {
        output.WriteLine(plan.CurrentVersion is null
            ? $"Package {package.Version}; the site has no deploy manifest, so every file is uploaded and none deleted."
            : $"Package {package.Version}; the site has {plan.CurrentVersion}.");
        output.WriteLine($"{plan.Added.Count} new, {plan.Changed.Count} changed, {plan.Removed.Count} to delete, {plan.Unchanged} unchanged.");
        foreach (var path in plan.Added)
        {
            output.WriteLine($"  + {path}");
        }

        foreach (var path in plan.Changed)
        {
            output.WriteLine($"  ~ {path}");
        }

        foreach (var path in plan.Removed)
        {
            output.WriteLine($"  - {path}");
        }
    }

    private async Task<bool> WaitForSiteAsync(string version, CancellationToken cancellationToken)
    {
        var deadline = time.GetUtcNow() + options.ReadyTimeout;
        string? last = null;
        while (true)
        {
            var state = await probe.ProbeAsync(cancellationToken);
            if (state.Runs(version))
            {
                output.WriteLine($"Done: the site runs {state.Version} and is ready.");
                return true;
            }

            if (state.Detail != last)
            {
                output.WriteLine($"  {state.Detail}");
                last = state.Detail;
            }

            if (time.GetUtcNow() >= deadline)
            {
                output.WriteLine($"The site did not report version {version} as ready within {options.ReadyTimeout.TotalSeconds:0} s. "
                    + "Its log is in App_Data/logs; run the tool again once it is fixed.");
                return false;
            }

            await Task.Delay(options.ProbeInterval, time, cancellationToken);
        }
    }

    private async Task Retry(string what, Func<Task> action, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await action();
                return;
            }
            catch (Exception e) when (attempt < options.Attempts && e is not OperationCanceledException)
            {
                output.WriteLine($"  Could not {what} ({e.Message}); trying again.");
                await Task.Delay(options.RetryDelay, time, cancellationToken);
            }
        }
    }

    private static Stream OfflinePage() =>
        Assembly.GetExecutingAssembly().GetManifestResourceStream(SitePaths.Offline)
        ?? throw new InvalidOperationException("The offline page is missing from the tool.");
}
