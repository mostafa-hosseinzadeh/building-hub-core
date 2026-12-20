namespace BuildingHub.Application.Jobs;

/// <summary>
/// A scheduled job (R-0022 FR-4, FR-5, ADR 0017). The runner calls <see cref="RunChunkAsync"/> when the job is due, in
/// whichever mode jobs run, holding its lease. A chunk ends before <see cref="JobContext.Deadline"/> (under 30
/// seconds) and returns a checkpoint when work is left, so a stopped application pool loses at most one chunk; the
/// runner keeps the checkpoint and calls again. Every chunk is safe to run twice (JOB-02): work is picked by state.
/// Each job's on-off switch and period are in configuration under <c>Jobs:{Name}</c> (JOB-08).
/// </summary>
public interface IJob
{
    /// <summary>A stable name in PascalCase, used in configuration, the job list and run history.</summary>
    string Name { get; }

    /// <summary>The time between the end of one run and the next, unless <c>Jobs:{Name}:PeriodMinutes</c> says
    /// otherwise.</summary>
    TimeSpan DefaultPeriod { get; }

    Task<JobChunkResult> RunChunkAsync(JobContext context);
}

/// <summary>What a chunk is given: the previous chunk's checkpoint (null for a fresh run), the moment after which it
/// starts no new work, the clock, and a token cancelled at the hard timeout or when the application stops.</summary>
public sealed record JobContext(string? Checkpoint, DateTimeOffset Deadline, TimeProvider Clock, CancellationToken CancellationToken)
{
    /// <summary>Whether the chunk should stop and return a checkpoint.</summary>
    public bool TimeIsUp => Clock.GetUtcNow() >= Deadline;
}

/// <summary>What a chunk did; a non-null <c>Checkpoint</c> means work is left and the next chunk starts from it.</summary>
public sealed record JobChunkResult(int Processed, int Failed = 0, int Skipped = 0, string? Checkpoint = null);
