using BuildingHub.Application.Common;
using BuildingHub.Application.Jobs;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Files;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Files;

/// <summary>Deletes uploads that no record took within <see cref="StoredFile.UnusedKeptFor"/>, such as those of a form
/// that was never sent. A linked file is never touched (R-0017 FR-5): each row is deleted only while it is unlinked, and
/// its content goes before that commits, so a failure leaves the row for the next run. Hourly.</summary>
public sealed class UnusedFilesCleanupJob(IAppDb db, IFileStore store, TimeProvider clock) : IJob
{
    public const int BatchSize = 100;

    public string Name => "UnusedFilesCleanup";

    public TimeSpan DefaultPeriod => TimeSpan.FromHours(1);

    public async Task<JobChunkResult> RunChunkAsync(JobContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var before = clock.GetUtcNow() - StoredFile.UnusedKeptFor;
        var files = await db.StoredFiles.IgnoreQueryFilters().AsNoTracking()
            .Where(f => f.LinkedAt == null && f.UploadedAt < before)
            .OrderBy(f => f.Id)
            .Select(f => new { f.Id, f.StorageKey })
            .Take(BatchSize)
            .ToListAsync(context.CancellationToken);
        var deleted = 0;
        foreach (var file in files)
        {
            if (context.TimeIsUp && deleted > 0)
            {
                break;
            }

            await db.InTransactionAsync<bool>(
                async token =>
                {
                    var gone = await db.StoredFiles.IgnoreQueryFilters().Where(f => f.Id == file.Id && f.LinkedAt == null).ExecuteDeleteAsync(token) > 0;
                    if (gone)
                    {
                        await store.DeleteAsync(file.StorageKey, token);
                    }

                    return Result.Success(gone);
                },
                context.CancellationToken);
            deleted++;
        }

        // Files are picked by age, so the next chunk needs no position; the checkpoint only says "more".
        return new JobChunkResult(deleted, Checkpoint: deleted < files.Count || files.Count == BatchSize ? "more" : null);
    }
}
