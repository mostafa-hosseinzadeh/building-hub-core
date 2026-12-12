using System.Reflection;
using BuildingHub.Contracts.System;

namespace BuildingHub.Api.Endpoints;

internal static class SystemEndpoints
{
    public static RouteGroupBuilder MapSystemEndpoints(this RouteGroupBuilder api)
    {
        var system = api.MapGroup("/system").WithTags("System");

        system.MapGet("/info", (IConfiguration configuration) =>
            {
                var version = typeof(SystemEndpoints).Assembly
                    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
                var source = configuration["App:SourceCodeUrl"] ?? "https://github.com/mostafa-hosseinzadeh/building-hub-core";
                return TypedResults.Ok(new SystemInfoResponse(version, source));
            })
            .AllowAnonymous()
            .WithName("GetSystemInfo");

        return system;
    }
}
