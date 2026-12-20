namespace BuildingHub.Domain.Jobs;

/// <summary>
/// One scheduled job's state (<c>System.JobLease</c>, central; R-0022 FR-4, FR-5, ADR 0017): when it is next due, which
/// instance holds it and until when, and the checkpoint of a run that stopped between chunks. The lease is claimed and
/// released with a conditional update, so with several instances, or a trigger call during an in-process tick, one
/// run happens per schedule (JOB-03); an instance that died stops holding it when the lease expires.
/// </summary>
public sealed class JobLease
{
    /// <summary>The longest job name.</summary>
    public const int MaxNameLength = 100;

    /// <summary>The longest checkpoint a job may keep.</summary>
    public const int MaxCheckpointLength = 4000;

    private JobLease()
    {
    }

    /// <summary>A job seen for the first time is due at once.</summary>
    public JobLease(string name, DateTimeOffset dueAt)
    {
        Name = name;
        DueAt = dueAt;
    }

    public string Name { get; private set; } = "";

    /// <summary>When the job should next run; a run that ends schedules the next from its end, so after downtime a job
    /// catches up once, not once per missed period (JOB-03).</summary>
    public DateTimeOffset DueAt { get; private set; }

    /// <summary>The instance running the job, or null.</summary>
    public string? LeasedBy { get; private set; }

    public DateTimeOffset? LeaseUntil { get; private set; }

    /// <summary>Where a chunked run stopped; null when the last run finished (FR-5).</summary>
    public string? Checkpoint { get; private set; }
}

/// <summary>How a run was started.</summary>
public enum JobTrigger
{
    /// <summary>The in-process timer (<c>Jobs:Mode=InProcess</c>).</summary>
    Schedule,

    /// <summary>The protected trigger URL called by the host's scheduled task (<c>Jobs:Mode=Triggered</c>).</summary>
    Triggered,

    /// <summary>The administrator's "Run now".</summary>
    Manual,

    /// <summary>The check after requests and at start-up that starts overdue jobs, in every mode.</summary>
    CatchUp,
}

/// <summary>Where a run ended.</summary>
public enum JobOutcome
{
    /// <summary>Started and not ended yet; a run left like this by a stopped instance becomes <see cref="Abandoned"/>.</summary>
    Running,

    /// <summary>The job finished its work.</summary>
    Succeeded,

    /// <summary>The chunk ended with work left; the checkpoint is kept and the job is due again at once.</summary>
    Paused,

    Failed,

    /// <summary>The instance stopped during the run; found when the lease is next claimed.</summary>
    Abandoned,
}

/// <summary>
/// One run of a job (<c>System.JobRun</c>, central; JOB-07, JOB-09 with <c>backend.jobs.statistics: database</c>): written
/// when it starts and again when it ends, outside the job's own transactions, so failed and abandoned runs show too.
/// Kept 30 days by the cleanup job. The error is a short summary, without secrets or personal data.
/// </summary>
public sealed class JobRun
{
    public const int MaxErrorLength = 500;

    private JobRun()
    {
    }

    public JobRun(string jobName, JobTrigger trigger, string instance, string? correlationId, DateTimeOffset startedAt)
    {
        JobName = jobName;
        Trigger = trigger;
        Instance = instance;
        CorrelationId = correlationId;
        StartedAt = startedAt;
        Outcome = JobOutcome.Running;
    }

    public long Id { get; private set; }

    public string JobName { get; private set; } = "";

    public JobTrigger Trigger { get; private set; }

    /// <summary>The machine and process that ran it.</summary>
    public string Instance { get; private set; } = "";

    public string? CorrelationId { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    public JobOutcome Outcome { get; private set; }

    public int Processed { get; private set; }

    public int Failed { get; private set; }

    public int Skipped { get; private set; }

    public string? Error { get; private set; }

    public void End(DateTimeOffset endedAt, JobOutcome outcome, int processed, int failed, int skipped, string? error)
    {
        EndedAt = endedAt;
        Outcome = outcome;
        (Processed, Failed, Skipped) = (processed, failed, skipped);
        Error = error is { Length: > MaxErrorLength } ? error[..MaxErrorLength] : error;
    }
}
