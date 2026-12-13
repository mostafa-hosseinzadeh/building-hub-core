using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Buildings;
using BuildingHub.Application.People;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingHub.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddBuildingHubApplication(this IServiceCollection services)
    {
        services.AddScoped<AuditLog>();
        services.AddScoped<UserRoles>();
        services.AddScoped<DataScopes>();
        services.AddScoped<Accounts>();
        services.AddScoped<RoleAssignments>();
        services.AddScoped<SetupBuilding>();
        services.AddScoped<BuildingSettings>();
        services.AddScoped<Apartments>();
        services.AddScoped<Persons>();
        services.AddScoped<Tenures>();
        services.AddScoped<Occupancy>();
        return services;
    }
}
