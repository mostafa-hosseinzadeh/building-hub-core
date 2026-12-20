using BuildingHub.Infrastructure.Jobs;
using BuildingHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BuildingHub.Api.Hosting;

/// <summary>Runs pending migrations when the app is started with <c>--migrate</c> (deploy/migrate.sh), then exits; or,
/// with <c>Database:MigrateOnStartup</c>, at start-up behind the maintenance page (R-0022 FR-7, ADR 0017). EF Core
/// takes a database lock for the migration, so two instances starting together apply it once.</summary>
internal static partial class DatabaseMigrator
{
    /// <summary>Serves the maintenance page and holds jobs back until the migrations are applied. A failure keeps the
    /// page until the application restarts.</summary>
    public static void MigrateAtStart(WebApplication app)
    {
        var startup = app.Services.GetRequiredService<StartupState>();
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DatabaseMigrator));
        startup.BeginMaintenance();
        app.Lifetime.ApplicationStarted.Register(() => _ = Task.Run(async () =>
        {
            try
            {
                await MigrateAsync(app.Services, app.Lifetime.ApplicationStopping);
                startup.EndMaintenance();
                app.Services.GetRequiredService<JobCatchUp>().PokeNow();
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                startup.Fail(e.GetType().Name);
                LogFailed(logger, e);
            }
        }));
    }

    public static async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DatabaseMigrator));
        var db = scope.ServiceProvider.GetRequiredService<BuildingHubDbContext>();
        // Creating the history table first stops EF Core from logging a failed query on a brand-new database.
        await db.GetService<IHistoryRepository>().CreateIfNotExistsAsync(cancellationToken);
        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        var names = string.Join(", ", pending);
        LogPending(logger, pending.Count, names);
        await db.Database.MigrateAsync(cancellationToken);
        LogDone(logger);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Applying {Count} migrations: {Migrations}")]
    private static partial void LogPending(ILogger logger, int count, string migrations);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Applying the migrations at start-up failed; the maintenance page stays until a restart.")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Database is up to date.")]
    private static partial void LogDone(ILogger logger);
}
