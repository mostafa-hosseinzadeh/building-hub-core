using BuildingHub.Application.Common;
using BuildingHub.Application.Jobs;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Infrastructure.Jobs;

/// <summary>Deletes job runs older than <c>Jobs:RunsRetentionDays</c> (30) in batches of 1,000, so the run history keeps a
/// rolling window (JOB-09). Daily; a chunk that runs out of time leaves the rest to the next.</summary>
public sealed class JobRunsCleanupJob(IAppDb db, TimeProvider clock, JobsOptions options) : IJob
{
    public const int BatchSize = 1000;

    public string Name => "JobRunsCleanup";

    public TimeSpan DefaultPeriod => TimeSpan.FromDays(1);

    public async Task<JobChunkResult> RunChunkAsync(JobContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var before = clock.GetUtcNow() - TimeSpan.FromDays(options.RunsRetentionDays);
        var deleted = 0;
        while (true)
        {
            var ids = await db.JobRuns.AsNoTracking().Where(r => r.StartedAt < before).OrderBy(r => r.Id).Select(r => r.Id).Take(BatchSize).ToListAsync(context.CancellationToken);
            if (ids.Count > 0)
            {
                deleted += await db.JobRuns.Where(r => ids.Contains(r.Id)).ExecuteDeleteAsync(context.CancellationToken);
            }

            if (ids.Count < BatchSize)
            {
                return new JobChunkResult(deleted);
            }

            if (context.TimeIsUp)
            {
                // The rows are picked by age, so the next chunk needs no position; the checkpoint only says "more".
                return new JobChunkResult(deleted, Checkpoint: "more");
            }
        }
    }
}
