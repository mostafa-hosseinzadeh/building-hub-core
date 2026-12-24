using BuildingHub.Infrastructure.Jobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace BuildingHub.Infrastructure.Logs;

/// <summary>The folder of the log files, <c>Logging:File:Path</c>. On shared hosting (ADR 0017) it is <c>App_Data/logs</c>
/// unless the path says otherwise: the host gives no console, and IIS never serves <c>App_Data</c>.</summary>
public static class LogFolder
{
    /// <summary>Null when the application logs to the console only.</summary>
    public static string? Of(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        var path = configuration["Logging:File:Path"];
        if (!string.IsNullOrWhiteSpace(path))
        {
            return path;
        }

        return configuration.GetValue("Hosting:Profile", HostingProfile.Container) == HostingProfile.SharedHosting
            ? Path.Combine(environment.ContentRootPath, "App_Data", "logs")
            : null;
    }
}
