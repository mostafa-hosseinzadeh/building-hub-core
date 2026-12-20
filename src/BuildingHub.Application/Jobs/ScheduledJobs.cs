using BuildingHub.Application.Billing;
using BuildingHub.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Jobs;

/// <summary>Starts trials of buildings that reached the free limit and sends the 14-, 7- and 1-day reminders, each
/// once however often it runs (R-0026 FR-1b, FR-6). Hourly.</summary>
public sealed class SubscriptionCheckJob(SubscriptionReminders reminders) : IJob
{
    public string Name => "SubscriptionCheck";

    public TimeSpan DefaultPeriod => TimeSpan.FromHours(1);

    public async Task<JobChunkResult> RunChunkAsync(JobContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new JobChunkResult(await reminders.RunAsync(context.CancellationToken));
    }
}

/// <summary>Forgets bot updates handled more than 7 days ago: messengers retry an update for a day at most, so older
/// rows no longer stop a repeat (ADR 0018). Daily.</summary>
public sealed class ReceivedUpdatesCleanupJob(IAppDb db, TimeProvider clock) : IJob
{
    public static readonly TimeSpan KeptFor = TimeSpan.FromDays(7);

    public string Name => "ReceivedUpdatesCleanup";

    public TimeSpan DefaultPeriod => TimeSpan.FromDays(1);

    public async Task<JobChunkResult> RunChunkAsync(JobContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var before = clock.GetUtcNow() - KeptFor;
        return new JobChunkResult(await db.ReceivedUpdates.Where(u => u.ReceivedAt < before).ExecuteDeleteAsync(context.CancellationToken));
    }
}
