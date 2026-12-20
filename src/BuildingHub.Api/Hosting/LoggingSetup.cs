using System.Globalization;
using Serilog;
using Serilog.Events;

namespace BuildingHub.Api.Hosting;

/// <summary>Serilog to the console and, when <c>Logging:File:Path</c> is set, to rolling files (14 days, 50 MB per file).
/// On shared hosting (<c>Hosting:Profile=SharedHosting</c>, ADR 0017) the files go to <c>App_Data/logs</c> unless the
/// path says otherwise: the host gives no console, and IIS never serves <c>App_Data</c>.</summary>
internal static class LoggingSetup
{
    public static WebApplicationBuilder AddBuildingHubLogging(this WebApplicationBuilder builder)
    {
        var filePath = builder.Configuration["Logging:File:Path"];
        if (string.IsNullOrWhiteSpace(filePath)
            && builder.Configuration.GetValue("Hosting:Profile", BuildingHub.Infrastructure.Jobs.HostingProfile.Container) == BuildingHub.Infrastructure.Jobs.HostingProfile.SharedHosting)
        {
            filePath = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "logs");
        }

        builder.Services.AddSerilog(logger =>
        {
            logger
                .MinimumLevel.Information()
                .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
                .Enrich.FromLogContext()
                .WriteTo.Console(
                    outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {CorrelationId} {SourceContext}: {Message:lj}{NewLine}{Exception}",
                    formatProvider: CultureInfo.InvariantCulture);
            if (!string.IsNullOrWhiteSpace(filePath))
            {
                logger.WriteTo.File(
                    Path.Combine(filePath, "buildinghub-.log"),
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: 14,
                    fileSizeLimitBytes: 50 * 1024 * 1024,
                    rollOnFileSizeLimit: true,
                    outputTemplate: "{Timestamp:yyyy-MM-ddTHH:mm:ss.fffZ} [{Level:u3}] {CorrelationId} {SourceContext}: {Message:lj}{NewLine}{Exception}",
                    formatProvider: CultureInfo.InvariantCulture);
            }
        });
        return builder;
    }
}
