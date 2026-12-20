using System.Text.Json.Serialization;

namespace BuildingHub.Contracts.System;

/// <summary>Where the application runs (R-0022 FR-3).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<HostingProfile>))]
public enum HostingProfile
{
    Container,
    SharedHosting,
}

/// <summary>How scheduled jobs are started (R-0022 FR-4).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<JobMode>))]
public enum JobMode
{
    InProcess,
    Triggered,
    Manual,
}

[JsonConverter(typeof(JsonStringEnumConverter<JobTrigger>))]
public enum JobTrigger
{
    Schedule,
    Triggered,
    Manual,
    CatchUp,
}

[JsonConverter(typeof(JsonStringEnumConverter<JobOutcome>))]
public enum JobOutcome
{
    Running,
    Succeeded,

    /// <summary>A chunk ended with work left; the job continues from its checkpoint.</summary>
    Paused,
    Failed,
    Abandoned,
}

/// <summary>The scheduled jobs for the administrator (R-0022 FR-4, FR-6).</summary>
public sealed record JobsResponse(HostingProfile Profile, JobMode Mode, bool TriggerConfigured, IReadOnlyList<JobItem> Jobs);

/// <summary>One job. <c>Overdue</c> when it is late by more than its period (FR-6); <c>Resuming</c> when a run stopped
/// with work left (FR-5).</summary>
public sealed record JobItem(
    string Name,
    bool Enabled,
    int PeriodMinutes,
    DateTimeOffset? DueAt,
    bool Overdue,
    bool Running,
    bool Resuming,
    JobRunItem? LastRun);

public sealed record JobRunItem(
    long Id,
    string Job,
    JobTrigger Trigger,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    JobOutcome Outcome,
    int Processed,
    int Failed,
    int Skipped,
    string? Error);

/// <summary>What one call of the trigger URL ran.</summary>
public sealed record JobsRunResponse(IReadOnlyList<JobRunItem> Runs);
