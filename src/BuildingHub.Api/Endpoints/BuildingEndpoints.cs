using BuildingHub.Api.Access;
using BuildingHub.Api.Hosting;
using BuildingHub.Application.Buildings;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Errors;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Api.Endpoints;

/// <summary>The setup wizard, and a building's settings and apartments (R-0001).</summary>
internal static class BuildingEndpoints
{
    /// <summary>The setup wizard, outside any building: it creates the first one (until step T.2).</summary>
    public static RouteGroupBuilder MapSetupEndpoints(this RouteGroupBuilder api)
    {
        var setupGroup = api.MapGroup("/building").WithTags("Building");

        setupGroup.MapPost("/setup", async (SetupRequest request, SetupCode setupCode, IAppDb db, SetupBuilding setup, CancellationToken cancellationToken) =>
            {
                // An installed system refuses a second setup whatever code is sent (R-0001 AC-1).
                if (await db.Tenants.AnyAsync(cancellationToken))
                {
                    return Problems.Of(ErrorCodes.BuildingAlreadyExists);
                }

                if (!setupCode.Matches(request.SetupCode))
                {
                    return Problems.Of(ErrorCodes.SetupCodeInvalid);
                }

                var result = await setup.ExecuteAsync(request, cancellationToken);
                return result.IsSuccess ? TypedResults.Ok(result.Value) : Problems.From(result.Errors);
            })
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingPolicies.Sensitive)
            .WithName("SetupBuilding")
            .Produces<SetupResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);
        return setupGroup;
    }

    /// <summary>The building's settings and apartments, under <c>/buildings/{route}</c>. Its manager configures it
    /// (R-0004 FR-3).</summary>
    public static RouteGroupBuilder MapBuildingEndpoints(this RouteGroupBuilder building)
    {
        building.WithTags("Building");
        building.MapGet("/", async (BuildingSettings settings, CancellationToken cancellationToken) =>
                Problems.From(await settings.GetAsync(cancellationToken)))
            .RequirePolicy(Policies.Authenticated)
            .WithName("GetBuilding")
            .Produces<BuildingResponse>()
            .ProducesProblem(StatusCodes.Status409Conflict);

        building.MapPost("/settings", async (UpdateBuildingSettingsRequest request, BuildingSettings settings, CancellationToken cancellationToken) =>
                Problems.From(await settings.UpdateAsync(request, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("UpdateBuildingSettings")
            .Produces<BuildingResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        MapApartmentEndpoints(building.MapGroup("/apartments").WithTags("Building"));
        return building;
    }

    private static void MapApartmentEndpoints(RouteGroupBuilder apartments)
    {
        apartments.MapGet("/", async (
                DateOnly? asOf,
                bool? active,
                string? sort,
                string? dir,
                int? page,
                int? pageSize,
                Apartments service,
                CancellationToken cancellationToken) =>
                Problems.From(await service.ListAsync(asOf, active, sort, dir, page, pageSize, cancellationToken)))
            .RequirePolicy(Policies.Authenticated)
            .WithName("ListApartments")
            .Produces<PagedList<ApartmentSummary>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        apartments.MapGet("/{id:long}", async (long id, DateOnly? asOf, Apartments service, CancellationToken cancellationToken) =>
                Problems.From(await service.GetAsync(id, asOf, cancellationToken)))
            .RequirePolicy(Policies.Authenticated)
            .WithName("GetApartment")
            .Produces<ApartmentDetails>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        apartments.MapPost("/", async (CreateApartmentRequest request, Apartments service, CancellationToken cancellationToken) =>
                Problems.From(await service.CreateAsync(request, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("CreateApartment")
            .Produces<ApartmentDetails>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        apartments.MapPost("/{id:long}/update", async (long id, UpdateApartmentRequest request, Apartments service, CancellationToken cancellationToken) =>
                Problems.From(await service.UpdateAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("UpdateApartment")
            .Produces<ApartmentDetails>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        apartments.MapPost("/{id:long}/attributes", async (long id, SetApartmentAttributesRequest request, Apartments service, CancellationToken cancellationToken) =>
                Problems.From(await service.SetAttributesAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("SetApartmentAttributes")
            .Produces<ApartmentDetails>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        apartments.MapPost("/{id:long}/deactivate", async (long id, Apartments service, CancellationToken cancellationToken) =>
                Problems.From(await service.SetActiveAsync(id, active: false, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("DeactivateApartment")
            .Produces<ApartmentDetails>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        apartments.MapPost("/{id:long}/activate", async (long id, Apartments service, CancellationToken cancellationToken) =>
                Problems.From(await service.SetActiveAsync(id, active: true, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("ActivateApartment")
            .Produces<ApartmentDetails>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
