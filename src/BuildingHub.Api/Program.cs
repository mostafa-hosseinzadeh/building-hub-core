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
// The same limit under IIS in-process hosting (the Windows package, ADR 0017); web.config sets it for IIS too.
builder.Services.Configure<Microsoft.AspNetCore.Builder.IISServerOptions>(iis => iis.MaxRequestBodySize = 6 * 1024 * 1024);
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
app.Services.GetRequiredService<BuildingHub.Infrastructure.Files.FileStorageOptions>();
app.Services.GetRequiredService<BuildingHub.Application.People.IBankNumberProtector>();
app.Services.GetRequiredService<BuildingHub.Application.Ledger.ILedgerSealKeys>();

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

if (app.Configuration.GetValue("Database:MigrateOnStartup", false))
{
    DatabaseMigrator.MigrateAtStart(app);
}

app.UseForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<MaintenanceMiddleware>();
app.UseSerilogRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRateLimiter();

// The catch-up check of every job mode (ADR 0017): after each request, at most once a minute, overdue jobs start in
// the background.
app.Use(async (context, next) =>
{
    await next(context);
    context.RequestServices.GetRequiredService<BuildingHub.Infrastructure.Jobs.JobCatchUp>().Poke();
});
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
