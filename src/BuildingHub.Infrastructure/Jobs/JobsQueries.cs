using BuildingHub.Application.Common;
using BuildingHub.Application.Jobs;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.System;
using BuildingHub.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Infrastructure.Jobs;

/// <summary>The job list and run history for the administrator (R-0022 FR-4, FR-6), read without tracking.</summary>
public sealed class JobsQueries(IAppDb db, IEnumerable<IJob> jobs, JobsOptions options, TimeProvider clock)
{
    public async Task<JobsResponse> ListAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var leases = await db.JobLeases.AsNoTracking().ToDictionaryAsync(l => l.Name, StringComparer.Ordinal, cancellationToken);
        var lastIds = await db.JobRuns.AsNoTracking().GroupBy(r => r.JobName).Select(g => g.Max(r => r.Id)).ToListAsync(cancellationToken);
        var last = await db.JobRuns.AsNoTracking().Where(r => lastIds.Contains(r.Id)).ToDictionaryAsync(r => r.JobName, StringComparer.Ordinal, cancellationToken);
        var items = jobs.OrderBy(j => j.Name, StringComparer.Ordinal).Select(job =>
        {
            var period = options.Period(job);
            leases.TryGetValue(job.Name, out var lease);
            var enabled = options.Enabled(job);
            return new JobItem(
                job.Name,
                enabled,
                (int)Math.Ceiling(period.TotalMinutes),
                lease?.DueAt,
                enabled && lease is not null && now > lease.DueAt + period,
                lease?.LeaseUntil > now,
                lease?.Checkpoint is not null,
                last.TryGetValue(job.Name, out var run) ? Item(run) : null);
        }).ToList();
        return new JobsResponse((Contracts.System.HostingProfile)(int)options.Profile, (Contracts.System.JobMode)(int)options.Mode, options.TriggerToken is not null, items);
    }

    /// <summary>Runs newest first, of one job or of all.</summary>
    public async Task<Result<PagedList<JobRunItem>>> RunsAsync(string? job, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var query = ListQuery.Parse(null, null, page, pageSize);
        var errors = new List<DomainError>(query.Errors);
        if (job is not null && !jobs.Any(j => j.Name == job))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "job"));
        }

        if (errors.Count > 0)
        {
            return Result.Failure<PagedList<JobRunItem>>(errors);
        }

        var list = query.Value;
        var runs = db.JobRuns.AsNoTracking();
        if (job is not null)
        {
            runs = runs.Where(r => r.JobName == job);
        }

        var total = await runs.CountAsync(cancellationToken);
        var rows = await runs.OrderByDescending(r => r.StartedAt).ThenByDescending(r => r.Id).Skip(list.Skip).Take(list.PageSize).ToListAsync(cancellationToken);
        return new PagedList<JobRunItem>([.. rows.Select(Item)], list.Page, list.PageSize, total);
    }

    public static JobRunItem Item(Domain.Jobs.JobRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return new JobRunItem(run.Id, run.JobName, (JobTrigger)(int)run.Trigger, run.StartedAt, run.EndedAt, (JobOutcome)(int)run.Outcome, run.Processed, run.Failed, run.Skipped, run.Error);
    }
}
