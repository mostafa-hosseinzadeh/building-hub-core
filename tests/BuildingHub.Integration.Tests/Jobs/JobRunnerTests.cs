using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BuildingHub.Application.Jobs;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.System;
using BuildingHub.Domain.Jobs;
using BuildingHub.Domain.Messaging;
using BuildingHub.Domain.Platform;
using BuildingHub.Infrastructure.Jobs;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using HostingProfile = BuildingHub.Contracts.System.HostingProfile;
using JobMode = BuildingHub.Contracts.System.JobMode;
using JobOutcome = BuildingHub.Contracts.System.JobOutcome;
using JobTrigger = BuildingHub.Contracts.System.JobTrigger;

namespace BuildingHub.Integration.Tests.Jobs;

/// <summary>The job runner (R-0022 FR-4, FR-5, FR-7, ADR 0017; JOB-02 to JOB-09): the trigger URL and its token, the
/// administrator's job list, history and "Run now", leases, checkpoints, failures, the cleanup jobs and the
/// maintenance page of migrate-at-start. Runs on both engines; the test host starts jobs only when told to.</summary>
public sealed class JobRunnerTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string TriggerToken = "test-trigger-token-5f1c2a";
    private const string Prefix = "/api/buildinghub/v1/";

    private readonly ChunkLog _log = new();
    private AppHost _host = null!;
    private ApiClient _admin = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(
            database,
            new Dictionary<string, string?> { ["Jobs:TriggerToken"] = TriggerToken },
            services =>
            {
                services.AddSingleton(_log);
                services.AddScoped<IJob, ChunkedJob>();
                services.AddScoped<IJob, FailingJob>();
            });
        await SetupData.RunAsync(_host);
        _admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    [Trait("AC", "R-0022.AC-3")]
    public async Task The_trigger_url_runs_nothing_without_its_token()
    {
        using var anonymous = _host.CreateClient();
        foreach (var header in new[] { null, "Bearer wrong-token", TriggerToken, "Basic " + TriggerToken })
        {
            using var refused = await TriggerAsync(anonymous, header);
            await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        }

        Assert.Equal(0, await _host.WithDbAsync(db => db.JobRuns.CountAsync()));

        using var accepted = await TriggerAsync(anonymous, "Bearer " + TriggerToken);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var ran = (await accepted.Content.ReadFromJsonAsync<JobsRunResponse>(TestContext.Current.CancellationToken))!;

        // Every enabled job is due when first seen; the failing test job fails and is recorded too.
        Assert.Equal(
            ["BankIdentifierEncryption", "ChunkedTest", "FailingTest", "IdempotencyCleanup", "JobRunsCleanup", "LedgerConsistency", "LedgerSeal", "ReceivedUpdatesCleanup", "SubscriptionCheck", "UnusedFilesCleanup"],
            ran.Runs.Select(r => r.Job).Order(StringComparer.Ordinal));
        Assert.All(ran.Runs, r => Assert.Equal(JobTrigger.Triggered, r.Trigger));

        // Nothing is due any more except the chunked job, which stopped with work left.
        using var again = await TriggerAsync(anonymous, "Bearer " + TriggerToken);
        Assert.Equal(["ChunkedTest"], (await again.Content.ReadFromJsonAsync<JobsRunResponse>(TestContext.Current.CancellationToken))!.Runs.Select(r => r.Job));
    }

    [Fact]
    public async Task Without_a_configured_token_the_trigger_url_refuses_every_call()
    {
        await using var host = await AppHost.StartAsync(database);
        using var anonymous = host.CreateClient();
        using var refused = await TriggerAsync(anonymous, "Bearer ");
        await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    [Trait("AC", "R-0022.AC-2")]
    public async Task An_overdue_job_runs_now_and_its_run_is_listed()
    {
        var now = _host.Clock.GetUtcNow();
        await _host.WithDbAsync(async db =>
        {
            db.JobLeases.Add(new JobLease("SubscriptionCheck", now.AddDays(-1).AddHours(-1)));
            return await db.SaveChangesAsync();
        });
        var before = await _admin.GetOkAsync<JobsResponse>("system/jobs");
        Assert.Equal((HostingProfile.Container, JobMode.Manual, true), (before.Profile, before.Mode, before.TriggerConfigured));
        var overdue = before.Jobs.Single(j => j.Name == "SubscriptionCheck");
        Assert.Equal((true, 60, (JobRunItem?)null), (overdue.Overdue, overdue.PeriodMinutes, overdue.LastRun));

        var run = await _admin.PostOkAsync<JobRunItem>("system/jobs/SubscriptionCheck/run", null);
        Assert.Equal((JobOutcome.Succeeded, JobTrigger.Manual), (run.Outcome, run.Trigger));

        var history = await _admin.GetOkAsync<PagedList<JobRunItem>>("system/jobs/runs?job=SubscriptionCheck");
        Assert.Equal(run.Id, Assert.Single(history.Items).Id);
        var after = (await _admin.GetOkAsync<JobsResponse>("system/jobs")).Jobs.Single(j => j.Name == "SubscriptionCheck");
        Assert.Equal((false, Stored(now.AddHours(1)), run.Id), (after.Overdue, Stored(after.DueAt!.Value), after.LastRun?.Id));

        using (var unknown = await _admin.PostAsync("system/jobs/NoSuchJob/run", null))
        {
            await ApiClient.AssertProblemAsync(unknown, HttpStatusCode.NotFound, ErrorCodes.NotFound);
        }

        using (var badFilter = await _admin.GetAsync("system/jobs/runs?job=NoSuchJob"))
        {
            await ApiClient.AssertProblemAsync(badFilter, HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
        }

        using var manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
        using var forbidden = await manager.PostAsync("system/jobs/SubscriptionCheck/run", null);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task A_chunked_job_resumes_from_its_checkpoint_and_a_held_lease_stops_a_second_run()
    {
        var first = await _admin.PostOkAsync<JobRunItem>("system/jobs/ChunkedTest/run", null);
        Assert.Equal((JobOutcome.Paused, 5), (first.Outcome, first.Processed));
        var paused = (await _admin.GetOkAsync<JobsResponse>("system/jobs")).Jobs.Single(j => j.Name == "ChunkedTest");
        Assert.Equal((true, Stored(_host.Clock.GetUtcNow())), (paused.Resuming, Stored(paused.DueAt!.Value)));

        var runner = _host.Factory.Services.GetRequiredService<JobRunner>();
        var resumed = Assert.Single(await runner.RunDueAsync(Domain.Jobs.JobTrigger.CatchUp, CancellationToken.None), r => r.JobName == "ChunkedTest");
        Assert.Equal(Domain.Jobs.JobOutcome.Succeeded, resumed.Outcome);
        Assert.Equal([null, "5"], _log.Checkpoints);
        Assert.Null(await _host.WithDbAsync(db => db.JobLeases.Where(l => l.Name == "ChunkedTest").Select(l => l.Checkpoint).SingleAsync()));

        // Another instance holds the lease, and left a run marked as running.
        var now = _host.Clock.GetUtcNow();
        await _host.WithDbAsync(async db =>
        {
            db.JobRuns.Add(new JobRun("ChunkedTest", Domain.Jobs.JobTrigger.Schedule, "other:1", null, now));
            await db.SaveChangesAsync();
            return await db.JobLeases.Where(l => l.Name == "ChunkedTest")
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.LeasedBy, "other:1").SetProperty(l => l.LeaseUntil, now.AddMinutes(2)));
        });
        using (var busy = await _admin.PostAsync("system/jobs/ChunkedTest/run", null))
        {
            await ApiClient.AssertProblemAsync(busy, HttpStatusCode.Conflict, ErrorCodes.JobBusy);
        }

        // Once the lease expires, the run left behind is abandoned and the job runs here.
        _host.Clock.Advance(TimeSpan.FromMinutes(3));
        Assert.Equal(JobOutcome.Paused, (await _admin.PostOkAsync<JobRunItem>("system/jobs/ChunkedTest/run", null)).Outcome);
        var outcomes = (await _admin.GetOkAsync<PagedList<JobRunItem>>("system/jobs/runs?job=ChunkedTest")).Items.Select(r => r.Outcome);
        Assert.Equal([JobOutcome.Paused, JobOutcome.Abandoned, JobOutcome.Succeeded, JobOutcome.Paused], outcomes);
    }

    [Fact]
    public async Task A_failing_job_is_recorded_and_tried_again_after_its_period()
    {
        var run = await _admin.PostOkAsync<JobRunItem>("system/jobs/FailingTest/run", null);
        Assert.Equal(JobOutcome.Failed, run.Outcome);
        Assert.Equal("InvalidOperationException: The test job failed.", run.Error);
        var job = (await _admin.GetOkAsync<JobsResponse>("system/jobs")).Jobs.Single(j => j.Name == "FailingTest");
        Assert.Equal((Stored(_host.Clock.GetUtcNow().AddMinutes(30)), false), (Stored(job.DueAt!.Value), job.Running));
    }

    [Fact]
    public async Task Old_runs_and_handled_updates_are_cleaned_up()
    {
        var now = _host.Clock.GetUtcNow();
        await _host.WithDbAsync(async db =>
        {
            db.JobRuns.Add(new JobRun("SubscriptionCheck", Domain.Jobs.JobTrigger.Schedule, "old:1", null, now.AddDays(-31)));
            db.JobRuns.Add(new JobRun("SubscriptionCheck", Domain.Jobs.JobTrigger.Schedule, "recent:1", null, now.AddDays(-29)));
            db.ReceivedUpdates.Add(new ReceivedUpdate(Messenger.Bale, 1, now.AddDays(-8)));
            db.ReceivedUpdates.Add(new ReceivedUpdate(Messenger.Bale, 2, now.AddDays(-6)));
            return await db.SaveChangesAsync();
        });

        Assert.Equal(1, (await _admin.PostOkAsync<JobRunItem>("system/jobs/JobRunsCleanup/run", null)).Processed);
        Assert.Equal(1, (await _admin.PostOkAsync<JobRunItem>("system/jobs/ReceivedUpdatesCleanup/run", null)).Processed);
        Assert.DoesNotContain("old:1", await _host.WithDbAsync(db => db.JobRuns.Select(r => r.Instance).ToListAsync()));
        Assert.Equal([2L], await _host.WithDbAsync(db => db.ReceivedUpdates.Select(u => u.UpdateId).ToListAsync()));
    }

    [Fact]
    public async Task During_migrations_at_start_requests_get_the_maintenance_page_and_jobs_wait()
    {
        var startup = _host.Factory.Services.GetRequiredService<StartupState>();
        using var anonymous = _host.CreateClient();
        startup.BeginMaintenance();
        try
        {
            using (var api = await anonymous.GetAsync("system/info"))
            {
                await ApiClient.AssertProblemAsync(api, HttpStatusCode.ServiceUnavailable, ErrorCodes.Unavailable);
                Assert.Equal(TimeSpan.FromSeconds(30), api.Headers.RetryAfter?.Delta);
            }

            using (var page = await anonymous.Http.GetAsync(new Uri("/", UriKind.Relative), TestContext.Current.CancellationToken))
            {
                Assert.Equal(HttpStatusCode.ServiceUnavailable, page.StatusCode);
                Assert.Contains("BuildingHub is getting ready.", await page.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
            }

            using (var live = await anonymous.Http.GetAsync(new Uri("/health/live", UriKind.Relative), TestContext.Current.CancellationToken))
            {
                Assert.Equal(HttpStatusCode.OK, live.StatusCode);
            }

            Assert.Empty(await _host.Factory.Services.GetRequiredService<JobRunner>().RunDueAsync(Domain.Jobs.JobTrigger.CatchUp, CancellationToken.None));
        }
        finally
        {
            startup.EndMaintenance();
        }

        using var info = await anonymous.GetAsync("system/info");
        Assert.Equal(HttpStatusCode.OK, info.StatusCode);
    }

    [Fact]
    public async Task Migrations_at_start_end_the_maintenance_page_by_themselves()
    {
        await using var host = await AppHost.StartAsync(database, new Dictionary<string, string?> { ["Database:MigrateOnStartup"] = "true" });
        using var anonymous = host.CreateClient();
        var status = HttpStatusCode.ServiceUnavailable;
        for (var i = 0; i < 100 && status != HttpStatusCode.OK; i++)
        {
            using var info = await anonymous.GetAsync("system/info");
            status = info.StatusCode;
            if (status != HttpStatusCode.OK)
            {
                await Task.Delay(100, TestContext.Current.CancellationToken);
            }
        }

        Assert.Equal(HttpStatusCode.OK, status);
    }

    /// <summary>A moment as both engines keep it: PostgreSQL to the microsecond.</summary>
    private static DateTimeOffset Stored(DateTimeOffset moment) => new(moment.UtcTicks / 10 * 10, TimeSpan.Zero);

    private static async Task<HttpResponseMessage> TriggerAsync(ApiClient client, string? authorization)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Prefix + "system/jobs/run-due");
        if (authorization is not null)
        {
            request.Headers.Authorization = AuthenticationHeaderValue.Parse(authorization);
        }

        return await client.Http.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>The checkpoints the chunked job was given, in order.</summary>
    public sealed class ChunkLog
    {
        public List<string?> Checkpoints { get; } = [];
    }

    /// <summary>Does five items per chunk out of ten.</summary>
    private sealed class ChunkedJob(ChunkLog log) : IJob
    {
        public string Name => "ChunkedTest";

        public TimeSpan DefaultPeriod => TimeSpan.FromDays(1);

        public Task<JobChunkResult> RunChunkAsync(JobContext context)
        {
            log.Checkpoints.Add(context.Checkpoint);
            return Task.FromResult(context.Checkpoint is null ? new JobChunkResult(5, Checkpoint: "5") : new JobChunkResult(5));
        }
    }

    private sealed class FailingJob : IJob
    {
        public string Name => "FailingTest";

        public TimeSpan DefaultPeriod => TimeSpan.FromMinutes(30);

        public Task<JobChunkResult> RunChunkAsync(JobContext context) => throw new InvalidOperationException("The test job failed.");
    }
}
