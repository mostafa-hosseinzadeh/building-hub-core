using System.Globalization;
using Serilog;
using Serilog.Events;

namespace BuildingHub.Api.Hosting;

/// <summary>Serilog to the console and, when there is a <see cref="BuildingHub.Infrastructure.Logs.LogFolder"/>, to rolling
/// files (14 days, 50 MB per file).</summary>
internal static class LoggingSetup
{
    public static WebApplicationBuilder AddBuildingHubLogging(this WebApplicationBuilder builder)
    {
        var filePath = BuildingHub.Infrastructure.Logs.LogFolder.Of(builder.Configuration, builder.Environment);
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
