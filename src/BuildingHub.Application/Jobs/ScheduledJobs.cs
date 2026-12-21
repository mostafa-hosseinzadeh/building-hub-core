using System.Globalization;
using BuildingHub.Application.Billing;
using BuildingHub.Application.Common;
using BuildingHub.Application.Ledger;
using BuildingHub.Application.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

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

/// <summary>Checks the ledger of every building, one after the other (R-0007 NFR-1). A building with findings counts as
/// failed, and each finding is logged as an error with ids only, for the operator (docs/deployment/README.md). Daily;
/// the checkpoint is the last building checked.</summary>
public sealed partial class LedgerConsistencyJob(IAppDb db, TenantScope scope, LedgerConsistency consistency, ILogger<LedgerConsistencyJob> logger) : IJob
{
    public string Name => "LedgerConsistency";

    public TimeSpan DefaultPeriod => TimeSpan.FromDays(1);

    public async Task<JobChunkResult> RunChunkAsync(JobContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var last = long.TryParse(context.Checkpoint, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
        var buildings = await db.Tenants.AsNoTracking().Where(t => t.Id > last).OrderBy(t => t.Id).Select(t => t.Id).ToListAsync(context.CancellationToken);
        var (processed, failed) = (0, 0);
        foreach (var building in buildings)
        {
            if (context.TimeIsUp && processed > 0)
            {
                return new JobChunkResult(processed, failed, Checkpoint: last.ToString(CultureInfo.InvariantCulture));
            }

            IReadOnlyList<LedgerFinding> findings;
            using (scope.Visit(building))
            {
                findings = await consistency.CheckAsync(context.CancellationToken);
            }

            foreach (var finding in findings)
            {
                LogFinding(logger, building, finding.Rule, finding.EntityType, finding.EntityId);
            }

            processed++;
            failed += findings.Count > 0 ? 1 : 0;
            last = building;
        }

        return new JobChunkResult(processed, failed);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The ledger of building {Building} breaks the rule {Rule}: {EntityType} {EntityId}.")]
    private static partial void LogFinding(ILogger logger, long building, string rule, string entityType, long entityId);
}

/// <summary>Forgets finished financial requests older than <see cref="Idempotency.KeptFor"/> (ADR 0010). Daily.</summary>
public sealed class IdempotencyCleanupJob(IAppDb db, TimeProvider clock) : IJob
{
    public string Name => "IdempotencyCleanup";

    public TimeSpan DefaultPeriod => TimeSpan.FromDays(1);

    public async Task<JobChunkResult> RunChunkAsync(JobContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var before = clock.GetUtcNow() - Idempotency.KeptFor;

        // Every building's records: the clean-up works in none.
        return new JobChunkResult(await db.IdempotencyRecords.IgnoreQueryFilters().Where(r => r.CreatedAt < before).ExecuteDeleteAsync(context.CancellationToken));
    }
}
