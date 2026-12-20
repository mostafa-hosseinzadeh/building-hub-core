using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using BuildingHub.Api.Access;
using BuildingHub.Api.Hosting;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.System;
using BuildingHub.Infrastructure.Jobs;

namespace BuildingHub.Api.Endpoints;

internal static class SystemEndpoints
{
    public static RouteGroupBuilder MapSystemEndpoints(this RouteGroupBuilder api)
    {
        var system = api.MapGroup("/system").WithTags("System");

        system.MapGet("/info", (IConfiguration configuration) =>
            {
                var version = typeof(SystemEndpoints).Assembly
                    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
                var source = configuration["App:SourceCodeUrl"] ?? "https://github.com/mostafa-hosseinzadeh/building-hub-core";
                return TypedResults.Ok(new SystemInfoResponse(version, source));
            })
            .AllowAnonymous()
            .WithName("GetSystemInfo");

        var jobs = system.MapGroup("/jobs");
        jobs.MapGet("", (JobsQueries queries, CancellationToken cancellationToken) => queries.ListAsync(cancellationToken))
            .RequirePolicy(Policies.Administration)
            .WithName("ListJobs");

        jobs.MapGet("/runs", async (string? job, int? page, int? pageSize, JobsQueries queries, CancellationToken cancellationToken) =>
                Problems.From(await queries.RunsAsync(job, page, pageSize, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("ListJobRuns");

        jobs.MapPost("/{name}/run", RunNowAsync)
            .RequirePolicy(Policies.Administration)
            .WithName("RunJobNow");

        jobs.MapPost("/run-due", RunDueAsync)
            .AllowAnonymous()
            .DisableAntiforgery()
            .RequireRateLimiting(RateLimitingPolicies.Sensitive)
            .WithName("RunDueJobs");

        return system;
    }

    /// <summary>The administrator's "Run now" (R-0022 FR-4, AC-2): one chunk of the job, due or not.</summary>
    private static async Task<IResult> RunNowAsync(string name, JobRunner runner, CancellationToken cancellationToken)
    {
        var (result, run) = await runner.RunNowAsync(name, cancellationToken);
        return result switch
        {
            RunNowResult.Ran => TypedResults.Ok(JobsQueries.Item(run!)),
            RunNowResult.Busy => Problems.Of(ErrorCodes.JobBusy, "The job is running."),
            _ => Problems.Of(ErrorCodes.NotFound, "There is no such job."),
        };
    }

    /// <summary>
    /// The trigger URL (<c>Jobs:Mode=Triggered</c>, ADR 0017), called by the host panel's scheduled task or an external
    /// scheduler with <c>Authorization: Bearer</c> and <c>Jobs:TriggerToken</c>. Without the right token, or when no token
    /// is configured, it answers 401 and runs nothing (AC-3). It needs no browser session, so no antiforgery token.
    /// </summary>
    private static async Task<IResult> RunDueAsync(HttpContext context, JobRunner runner, JobsOptions options, CancellationToken cancellationToken)
    {
        if (options.TriggerToken is not { } expected || !TokenMatches(context.Request.Headers.Authorization.ToString(), expected))
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "The trigger token is missing or wrong.",
                extensions: new Dictionary<string, object?> { ["code"] = ErrorCodes.Unauthorized });
        }

        var runs = await runner.RunDueAsync(BuildingHub.Domain.Jobs.JobTrigger.Triggered, cancellationToken);
        return TypedResults.Ok(new JobsRunResponse([.. runs.Select(JobsQueries.Item)]));
    }

    /// <summary>Compares in constant time; hashing first makes the lengths equal.</summary>
    private static bool TokenMatches(string header, string expected)
    {
        const string Scheme = "Bearer ";
        if (!header.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(header[Scheme.Length..].Trim())),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
    }
}
