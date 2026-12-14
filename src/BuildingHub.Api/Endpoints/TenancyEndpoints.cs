using BuildingHub.Api.Access;
using BuildingHub.Api.Hosting;
using BuildingHub.Application.Tenancy;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Tenancy;

namespace BuildingHub.Api.Endpoints;

/// <summary>The installation wizard, building routes, and the administrator's buildings and settings (R-0023).</summary>
internal static class TenancyEndpoints
{
    /// <summary>The setting that turns the installation wizard off (R-0023 FR-1); on unless set to false.</summary>
    public const string WizardEnabledSetting = "Setup:WizardEnabled";

    public static bool WizardEnabled(IConfiguration configuration) =>
        configuration?.GetValue<bool?>(WizardEnabledSetting) ?? true;

    public static RouteGroupBuilder MapTenancyEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/setup", async (SetupRequest request, IConfiguration configuration, Installation installation, CancellationToken cancellationToken) =>
            {
                // A closed wizard answers as if it did not exist (R-0023 AC-1).
                if (!await installation.IsWizardOpenAsync(WizardEnabled(configuration), cancellationToken))
                {
                    return Problems.Of(Contracts.Errors.ErrorCodes.NotFound, "Not found.");
                }

                if (request?.Administrator is null)
                {
                    return Problems.From([new Domain.Common.DomainError(Domain.Common.TextRules.Required, "administrator")]);
                }

                var created = await installation.CreateAdministratorAsync(request.Administrator, AdministratorSource.Wizard, cancellationToken);
                return created.IsSuccess ? TypedResults.Ok(new SetupResponse(created.Value)) : Problems.From(created.Errors);
            })
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingPolicies.Sensitive)
            .WithTags("Setup")
            .WithName("Setup")
            .Produces<SetupResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // The manager reaches a building without a route by its id, to set the route (R-0023 FR-3).
        api.MapPost("/access/buildings/{id:long}/route", async (long id, RouteRequest request, BuildingRoutes routes, CancellationToken cancellationToken) =>
                Problems.From(await routes.SetFirstAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Authenticated)
            .WithTags("Access")
            .WithName("SetBuildingRoute")
            .Produces<RouteResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        MapPlatformBuildings(api.MapGroup("/platform/buildings").WithTags("Platform"));
        MapPlatformSettings(api.MapGroup("/platform/settings").WithTags("Platform"));
        return api;
    }

    private static void MapPlatformBuildings(RouteGroupBuilder buildings)
    {
        buildings.MapGet("/", async (string? search, string? status, int? page, int? pageSize, PlatformBuildings service, CancellationToken cancellationToken) =>
                Problems.From(await service.ListAsync(search, status, page, pageSize, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("ListPlatformBuildings")
            .Produces<PagedList<PlatformBuildingSummary>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        buildings.MapGet("/{id:long}", async (long id, PlatformBuildings service, CancellationToken cancellationToken) =>
                Problems.From(await service.GetAsync(id, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("GetPlatformBuilding")
            .Produces<PlatformBuildingDetails>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        buildings.MapPost("/{id:long}/route", async (long id, RouteRequest request, BuildingRoutes routes, CancellationToken cancellationToken) =>
                Problems.From(await routes.ChangeAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("ChangeBuildingRoute")
            .Produces<RouteResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        buildings.MapPost("/{id:long}/redirects/remove", async (long id, RouteRequest request, BuildingRoutes routes, CancellationToken cancellationToken) =>
                Problems.From(await routes.RemoveRedirectAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("RemoveBuildingRedirect")
            .Produces<RouteResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        buildings.MapPost("/{id:long}/suspend", async (long id, SuspendBuildingRequest request, PlatformBuildings service, CancellationToken cancellationToken) =>
                Problems.From(await service.SuspendAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("SuspendBuilding")
            .Produces<PlatformBuildingDetails>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        buildings.MapPost("/{id:long}/reactivate", async (long id, PlatformBuildings service, CancellationToken cancellationToken) =>
                Problems.From(await service.ReactivateAsync(id, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("ReactivateBuilding")
            .Produces<PlatformBuildingDetails>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        buildings.MapPost("/{id:long}/archive", async (long id, ArchiveBuildingRequest request, PlatformBuildings service, CancellationToken cancellationToken) =>
                Problems.From(await service.ArchiveAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("ArchiveBuilding")
            .Produces<PlatformBuildingDetails>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static void MapPlatformSettings(RouteGroupBuilder settings)
    {
        settings.MapGet("/", async (PlatformSettingsService service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.GetAsync(cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("GetPlatformSettings")
            .Produces<PlatformSettingsResponse>();

        settings.MapPost("/", async (UpdatePlatformSettingsRequest request, PlatformSettingsService service, CancellationToken cancellationToken) =>
                Problems.From(await service.UpdateAsync(request, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("UpdatePlatformSettings")
            .Produces<PlatformSettingsResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
