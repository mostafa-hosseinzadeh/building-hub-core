using BuildingHub.Api.Access;
using BuildingHub.Api.Endpoints;
using BuildingHub.Api.Hosting;
using BuildingHub.Application;
using BuildingHub.Infrastructure;
using BuildingHub.Infrastructure.Persistence;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.AddBuildingHubLogging();
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = 6 * 1024 * 1024);
builder.Services.AddBuildingHubApplication();
builder.Services.AddBuildingHubInfrastructure();
builder.Services.AddBuildingHubAccess(builder.Environment.IsDevelopment());
builder.Services.AddBuildingHubProblemDetails();
builder.Services.AddBuildingHubRateLimiting();
builder.Services.AddBuildingHubForwardedHeaders();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<BuildingHubDbContext>("database", tags: ["ready"]);

var app = builder.Build();

// Fail at start-up, not on the first request, when required configuration is missing.
BuildingHub.Infrastructure.DependencyInjection.GetConnectionString(app.Configuration);

if (args.Contains("--migrate"))
{
    await DatabaseMigrator.MigrateAsync(app.Services);
    return;
}

if (args.Contains(CreateAdminCommand.Name))
{
    Environment.ExitCode = await CreateAdminCommand.RunAsync(app.Services, args);
    return;
}

app.UseForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseSerilogRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRateLimiter();
app.UseMiddleware<PageRoutesMiddleware>();
app.UseBlazorFrameworkFiles();
app.UseRouting();
app.UseAuthentication();
app.UseMiddleware<BuildingScopeMiddleware>();
app.UseMiddleware<AntiforgeryMiddleware>();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapHealthChecks("/health/live", new() { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();
app.MapBuildingHubApi();
app.MapStaticAssets();
// Client-side routes get index.html; unknown API and health paths stay 404 problems, and wrong methods stay 405.
app.MapFallbackToFile("/", "index.html");
app.MapFallbackToFile("{*path:regex(^(?!api/|health/)):nonfile}", "index.html");

await app.RunAsync();
