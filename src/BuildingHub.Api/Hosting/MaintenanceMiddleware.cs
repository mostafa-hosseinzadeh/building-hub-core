using BuildingHub.Api.Endpoints;
using BuildingHub.Contracts.Errors;
using BuildingHub.Infrastructure.Jobs;

namespace BuildingHub.Api.Hosting;

/// <summary>
/// While migrations run at start-up (<c>Database:MigrateOnStartup</c>, R-0022 FR-7, ADR 0017), every request but
/// <c>/health/live</c> gets 503 with <c>Retry-After</c>: API calls a problem with <c>server.unavailable</c>, pages a small
/// page in Persian and English that reloads itself. A failed migration keeps the page until the application restarts;
/// the log says why.
/// </summary>
internal sealed class MaintenanceMiddleware(RequestDelegate next, StartupState startup)
{
    private static readonly Lazy<string> Page = new(() =>
    {
        using var stream = typeof(MaintenanceMiddleware).Assembly.GetManifestResourceStream("BuildingHub.Api.Hosting.maintenance.html")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });

    public async Task InvokeAsync(HttpContext context, IProblemDetailsService problems)
    {
        if (startup.IsReady || context.Request.Path.StartsWithSegments("/health/live", StringComparison.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.Headers.RetryAfter = "30";
        context.Response.Headers.CacheControl = "no-store";
        if (context.Request.Path.StartsWithSegments(ApiRoutes.Prefix, StringComparison.OrdinalIgnoreCase)
            || context.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
        {
            await problems.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails =
                {
                    Status = StatusCodes.Status503ServiceUnavailable,
                    Title = "The application is being updated. Try again shortly.",
                    Extensions = { ["code"] = ErrorCodes.Unavailable },
                },
            });
            return;
        }

        context.Response.ContentType = "text/html; charset=utf-8";
        await context.Response.WriteAsync(Page.Value);
    }
}
