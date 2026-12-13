using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Buildings;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingHub.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddBuildingHubApplication(this IServiceCollection services)
    {
        services.AddScoped<AuditLog>();
        services.AddScoped<UserRoles>();
        services.AddScoped<SetupBuilding>();
        services.AddScoped<BuildingSettings>();
        services.AddScoped<Apartments>();
        return services;
    }
}
