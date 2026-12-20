using BuildingHub.Application.Jobs;
using Microsoft.Extensions.Configuration;

namespace BuildingHub.Infrastructure.Jobs;

/// <summary>How jobs run (<c>Jobs:Mode</c>, ADR 0017). The hosting profile chooses the default.</summary>
public enum JobMode
{
    /// <summary>An in-process timer runs due jobs; the default in containers.</summary>
    InProcess,

    /// <summary><c>POST system/jobs/run-due</c> with the trigger token runs due jobs.</summary>
    Triggered,

    /// <summary>Only the administrator's "Run now" and the catch-up check run jobs; the default on shared hosting, where
    /// a trigger needs the token and a scheduled task set up first.</summary>
    Manual,
}

/// <summary>Where the application runs (<c>Hosting:Profile</c>, R-0022 FR-3, ADR 0017).</summary>
public enum HostingProfile
{
    Container,
    SharedHosting,
}

/// <summary>The job settings, read once at start-up (JOB-08). Each job also has <c>Jobs:{Name}:Enabled</c> (true) and
/// <c>Jobs:{Name}:PeriodMinutes</c>.</summary>
public sealed class JobsOptions
{
    private readonly IConfiguration _configuration;

    public JobsOptions(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _configuration = configuration;
        Profile = configuration.GetValue("Hosting:Profile", HostingProfile.Container);
        Mode = configuration.GetValue("Jobs:Mode", Profile == HostingProfile.SharedHosting ? JobMode.Manual : JobMode.InProcess);
        TriggerToken = configuration["Jobs:TriggerToken"] is { Length: > 0 } token ? token : null;
        TickSeconds = Math.Max(1, configuration.GetValue("Jobs:TickSeconds", 15));
        CatchUpSeconds = configuration.GetValue("Jobs:CatchUpSeconds", 60);
        ChunkSeconds = Math.Clamp(configuration.GetValue("Jobs:ChunkSeconds", 25), 1, 29);
        LeaseSeconds = Math.Max(ChunkSeconds * 2, configuration.GetValue("Jobs:LeaseSeconds", 120));
        RunsRetentionDays = Math.Max(1, configuration.GetValue("Jobs:RunsRetentionDays", 30));
    }

    public HostingProfile Profile { get; }

    public JobMode Mode { get; }

    /// <summary>The bearer token of the trigger URL; without one the URL refuses every call.</summary>
    public string? TriggerToken { get; }

    /// <summary>How often the in-process timer looks for due jobs.</summary>
    public int TickSeconds { get; }

    /// <summary>The least time between two catch-up checks; 0 turns the check off (tests).</summary>
    public int CatchUpSeconds { get; }

    /// <summary>The longest a chunk runs before it returns a checkpoint (under 30 seconds).</summary>
    public int ChunkSeconds { get; }

    /// <summary>How long a claimed lease lasts; an instance that stops holds it no longer than this.</summary>
    public int LeaseSeconds { get; }

    public int RunsRetentionDays { get; }

    public bool Enabled(IJob job) => _configuration.GetValue($"Jobs:{job?.Name}:Enabled", true);

    public TimeSpan Period(IJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        var minutes = _configuration.GetValue<double?>($"Jobs:{job.Name}:PeriodMinutes");
        return minutes is > 0 ? TimeSpan.FromMinutes(minutes.Value) : job.DefaultPeriod;
    }
}
