using System.Diagnostics;
using BuildingHub.Application.Jobs;
using BuildingHub.Domain.Jobs;
using BuildingHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BuildingHub.Infrastructure.Jobs;

/// <summary>What became of a "Run now".</summary>
public enum RunNowResult
{
    Ran,
    NotFound,

    /// <summary>Another run holds the job's lease.</summary>
    Busy,
}

/// <summary>
/// Runs scheduled jobs (R-0022 FR-4, FR-5, ADR 0017; JOB-02 to JOB-09). Every way of starting jobs (the in-process
/// timer, the trigger URL, "Run now" and the catch-up check) comes here. For each job it claims the lease with a
/// conditional update, so one instance runs it at a time; records the run in <c>System.JobRun</c> before and after,
/// outside the job's own work; runs one chunk with a deadline and a hard timeout; then moves the due time on by the
/// job's period from the end of the run, or keeps the checkpoint and makes the job due at once when work is left.
/// </summary>
public sealed partial class JobRunner(IServiceScopeFactory scopes, JobsOptions options, StartupState startup, TimeProvider clock, ILogger<JobRunner> logger)
{
    /// <summary>The machine and process, recorded with each lease and run.</summary>
    public static readonly string Instance = $"{Environment.MachineName}:{Environment.ProcessId}";

    private IReadOnlyList<string>? _names;

    /// <summary>The names of the registered jobs.</summary>
    public IReadOnlyList<string> Names
    {
        get
        {
            if (_names is null)
            {
                using var scope = scopes.CreateScope();
                _names = [.. scope.ServiceProvider.GetServices<IJob>().Select(j => j.Name).Order(StringComparer.Ordinal)];
            }

            return _names;
        }
    }

    /// <summary>Runs one chunk of every enabled job that is due, oldest due first, until none is left or the call has
    /// used its chunk time; a job that stops with work left is due again and continues on the next call.</summary>
    public async Task<IReadOnlyList<JobRun>> RunDueAsync(JobTrigger trigger, CancellationToken cancellationToken)
    {
        if (!startup.IsReady)
        {
            return [];
        }

        await EnsureLeasesAsync(cancellationToken);
        var stopAt = clock.GetUtcNow().AddSeconds(options.ChunkSeconds);
        List<string> due;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BuildingHubDbContext>();
            var now = clock.GetUtcNow();
            var leases = await db.JobLeases.AsNoTracking().Where(l => l.DueAt <= now).ToListAsync(cancellationToken);
            var enabled = scope.ServiceProvider.GetServices<IJob>().Where(options.Enabled).Select(j => j.Name).ToHashSet(StringComparer.Ordinal);
            due = [.. leases.Where(l => enabled.Contains(l.Name)).OrderBy(l => l.DueAt).Select(l => l.Name)];
        }

        var runs = new List<JobRun>();
        foreach (var name in due)
        {
            if (clock.GetUtcNow() >= stopAt || cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (await RunOneAsync(name, trigger, force: false, cancellationToken) is { } run)
            {
                runs.Add(run);
            }
        }

        return runs;
    }

    /// <summary>The administrator's "Run now": one chunk at once, due or not, enabled or not (AC-2).</summary>
    public async Task<(RunNowResult Result, JobRun? Run)> RunNowAsync(string name, CancellationToken cancellationToken)
    {
        if (!Names.Contains(name, StringComparer.Ordinal))
        {
            return (RunNowResult.NotFound, null);
        }

        await EnsureLeasesAsync(cancellationToken);
        var run = await RunOneAsync(name, JobTrigger.Manual, force: true, cancellationToken);
        return run is null ? (RunNowResult.Busy, null) : (RunNowResult.Ran, run);
    }

    /// <summary>Adds the lease row of a job seen for the first time, due at once. Two instances adding the same row
    /// at once is harmless: one insert wins.</summary>
    private async Task EnsureLeasesAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BuildingHubDbContext>();
        var known = await db.JobLeases.AsNoTracking().Select(l => l.Name).ToListAsync(cancellationToken);
        var missing = Names.Except(known, StringComparer.Ordinal).ToList();
        if (missing.Count == 0)
        {
            return;
        }

        var now = clock.GetUtcNow();
        foreach (var name in missing)
        {
            db.JobLeases.Add(new JobLease(name, now));
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Another instance added them first.
        }
    }

    private async Task<JobRun?> RunOneAsync(string name, JobTrigger trigger, bool force, CancellationToken cancellationToken)
    {
        await using var recordScope = scopes.CreateAsyncScope();
        var db = recordScope.ServiceProvider.GetRequiredService<BuildingHubDbContext>();
        var now = clock.GetUtcNow();
        var leaseUntil = now.AddSeconds(options.LeaseSeconds);
        var claimed = await db.JobLeases
            .Where(l => l.Name == name && (l.LeaseUntil == null || l.LeaseUntil < now) && (force || l.DueAt <= now))
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.LeasedBy, Instance).SetProperty(l => l.LeaseUntil, leaseUntil), cancellationToken);
        if (claimed == 0)
        {
            return null;
        }

        // A run still marked as running has no lease any more: its instance stopped (JOB-09).
        await db.JobRuns.Where(r => r.JobName == name && r.Outcome == JobOutcome.Running)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Outcome, JobOutcome.Abandoned).SetProperty(r => r.EndedAt, now), cancellationToken);
        var lease = await db.JobLeases.AsNoTracking().SingleAsync(l => l.Name == name, cancellationToken);
        var correlationId = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");
        var run = new JobRun(name, trigger, Instance, correlationId, now);
        db.JobRuns.Add(run);
        await SaveRecordAsync(db, cancellationToken);

        using var logScope = logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = correlationId, ["Job"] = name });
        LogStarted(logger, name, trigger, lease.Checkpoint is not null);
        var started = Stopwatch.GetTimestamp();
        JobChunkResult? result = null;
        string? error = null;
        var outcome = JobOutcome.Failed;
        var period = TimeSpan.Zero;
        try
        {
            await using var jobScope = scopes.CreateAsyncScope();
            var job = jobScope.ServiceProvider.GetServices<IJob>().Single(j => j.Name == name);
            period = options.Period(job);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(options.ChunkSeconds + 5));
            result = await job.RunChunkAsync(new JobContext(lease.Checkpoint, now.AddSeconds(options.ChunkSeconds), clock, timeout.Token));
            outcome = result.Checkpoint is null ? JobOutcome.Succeeded : JobOutcome.Paused;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The application is stopping: the run is left for the next start, due as it was.
            outcome = JobOutcome.Abandoned;
            error = "The application stopped during the run.";
        }
        catch (Exception e)
        {
            error = $"{e.GetType().Name}: {e.Message}";
            LogFailed(logger, e, name);
        }

        var end = clock.GetUtcNow();
        var (dueAt, checkpoint) = outcome switch
        {
            JobOutcome.Paused => (end, result!.Checkpoint),
            JobOutcome.Abandoned => (lease.DueAt, lease.Checkpoint),

            // A failed run keeps its checkpoint and is tried again after its period (JOB-05).
            JobOutcome.Failed => (end + period, lease.Checkpoint),
            _ => (end + period, (string?)null),
        };
        if (checkpoint is { Length: > JobLease.MaxCheckpointLength })
        {
            (outcome, error, checkpoint) = (JobOutcome.Failed, "The checkpoint is too long.", lease.Checkpoint);
        }

        // Released even when the application is stopping, so a restart need not wait for the lease to expire.
        await db.JobLeases.Where(l => l.Name == name && l.LeasedBy == Instance)
            .ExecuteUpdateAsync(
                s => s.SetProperty(l => l.LeasedBy, (string?)null).SetProperty(l => l.LeaseUntil, (DateTimeOffset?)null)
                    .SetProperty(l => l.DueAt, dueAt).SetProperty(l => l.Checkpoint, checkpoint),
                CancellationToken.None);
        run.End(end, outcome, result?.Processed ?? 0, result?.Failed ?? 0, result?.Skipped ?? 0, error);
        await SaveRecordAsync(db, CancellationToken.None);
        var durationMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        LogEnded(logger, name, outcome, durationMs, run.Processed, run.Failed, run.Skipped);
        return run;
    }

    /// <summary>A failure to write the run history never fails the job; it is logged (JOB-09).</summary>
    private async Task SaveRecordAsync(BuildingHubDbContext db, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e)
        {
            LogRecordFailed(logger, e);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Job {Job} started ({Trigger}, resuming: {Resuming}).")]
    private static partial void LogStarted(ILogger logger, string job, JobTrigger trigger, bool resuming);

    [LoggerMessage(Level = LogLevel.Information, Message = "Job {Job} ended {Outcome} in {DurationMs:0} ms: {Processed} processed, {Failed} failed, {Skipped} skipped.")]
    private static partial void LogEnded(ILogger logger, string job, JobOutcome outcome, double durationMs, int processed, int failed, int skipped);

    [LoggerMessage(Level = LogLevel.Error, Message = "Job {Job} failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception, string job);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The job run history could not be written.")]
    private static partial void LogRecordFailed(ILogger logger, Exception exception);
}
