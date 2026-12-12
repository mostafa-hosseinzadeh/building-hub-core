using BuildingHub.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingHub.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddBuildingHubInfrastructure(this IServiceCollection services)
    {
        services.AddDbContext<BuildingHubDbContext>((provider, options) =>
            options.UseBuildingHubDatabase(GetConnectionString(provider.GetRequiredService<IConfiguration>())));
        return services;
    }

    /// <summary>The database connection string; missing configuration stops the app at start-up (CONF rules).</summary>
    public static string GetConnectionString(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var connectionString = configuration.GetConnectionString(DatabaseOptions.ConnectionStringName);
        return string.IsNullOrWhiteSpace(connectionString)
            ? throw new InvalidOperationException(
                $"ConnectionStrings:{DatabaseOptions.ConnectionStringName} is required (environment variable ConnectionStrings__{DatabaseOptions.ConnectionStringName}).")
            : connectionString;
    }
}
