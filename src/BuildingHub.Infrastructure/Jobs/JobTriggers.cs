using BuildingHub.Domain.Jobs;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BuildingHub.Infrastructure.Jobs;

/// <summary>Whether the database is ready for jobs: at once, or once migrate-at-start has finished (R-0022 FR-7).</summary>
public sealed class StartupState
{
    private volatile bool _ready = true;
    private volatile string? _failure;

    public bool IsReady => _ready;

    /// <summary>Why the migration at start-up failed; the maintenance page stays until a restart.</summary>
    public string? Failure => _failure;

    public void BeginMaintenance() => _ready = false;

    public void EndMaintenance() => _ready = true;

    public void Fail(string reason) => _failure = reason;
}

/// <summary>The in-process timer (<c>Jobs:Mode=InProcess</c>): looks for due jobs every <c>Jobs:TickSeconds</c>.</summary>
internal sealed partial class InProcessJobTimer(JobRunner runner, JobsOptions options, ILogger<InProcessJobTimer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.Mode != JobMode.InProcess)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.TickSeconds));
        do
        {
            try
            {
                await runner.RunDueAsync(JobTrigger.Schedule, stoppingToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFailed(logger, e);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Looking for due jobs failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}

/// <summary>
/// The catch-up check of every mode (R-0022 FR-4, ADR 0017): after requests and at start-up, at most once every
/// <c>Jobs:CatchUpSeconds</c>, due jobs are started in the background, so an application pool that slept through its
/// trigger still runs them when someone visits. The request never waits for them.
/// </summary>
public sealed partial class JobCatchUp(JobRunner runner, JobsOptions options, TimeProvider clock, IHostApplicationLifetime lifetime, ILogger<JobCatchUp> logger)
{
    private long _lastTicks = long.MinValue;
    private int _running;

    /// <summary>Starts the check now, whatever the time since the last, as when migrate-at-start has finished.</summary>
    public void PokeNow()
    {
        Interlocked.Exchange(ref _lastTicks, long.MinValue);
        Poke();
    }

    public void Poke()
    {
        if (options.CatchUpSeconds <= 0)
        {
            return;
        }

        var now = clock.GetUtcNow().UtcTicks;
        var last = Interlocked.Read(ref _lastTicks);
        if (now - last < TimeSpan.FromSeconds(options.CatchUpSeconds).Ticks
            || Interlocked.CompareExchange(ref _lastTicks, now, last) != last
            || Interlocked.CompareExchange(ref _running, 1, 0) != 0)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await runner.RunDueAsync(JobTrigger.CatchUp, lifetime.ApplicationStopping);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFailed(logger, e);
            }
            finally
            {
                Interlocked.Exchange(ref _running, 0);
            }
        });
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The job catch-up check failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}

/// <summary>Runs the catch-up check once the application has started.</summary>
internal sealed class JobCatchUpAtStart(JobCatchUp catchUp, IHostApplicationLifetime lifetime) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        lifetime.ApplicationStarted.Register(catchUp.Poke);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
