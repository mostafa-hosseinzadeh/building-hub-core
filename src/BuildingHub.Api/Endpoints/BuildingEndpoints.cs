using BuildingHub.Api.Access;
using BuildingHub.Application.Buildings;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;

namespace BuildingHub.Api.Endpoints;

/// <summary>A building's settings and apartments (R-0001).</summary>
internal static class BuildingEndpoints
{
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

        MapBlockEndpoints(building.MapGroup("/blocks").WithTags("Building"));
        MapApartmentEndpoints(building.MapGroup("/apartments").WithTags("Building"));
        return building;
    }

    private static void MapBlockEndpoints(RouteGroupBuilder blocks)
    {
        blocks.MapGet("/", async (Blocks service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListAsync(cancellationToken)))
            .RequirePolicy(Policies.ManagementRead)
            .WithName("ListBlocks");

        blocks.MapPost("/divide", async (DivideBuildingRequest request, Blocks service, CancellationToken cancellationToken) =>
                Problems.From(await service.DivideAsync(request, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("DivideBuilding")
            .Produces<IReadOnlyList<BlockItem>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        blocks.MapPost("/", async (SaveBlockRequest request, Blocks service, CancellationToken cancellationToken) =>
                Problems.From(await service.AddAsync(request, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("AddBlock")
            .Produces<IReadOnlyList<BlockItem>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        blocks.MapPost("/order", async (OrderBlocksRequest request, Blocks service, CancellationToken cancellationToken) =>
                Problems.From(await service.OrderAsync(request, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("OrderBlocks")
            .Produces<IReadOnlyList<BlockItem>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        blocks.MapPost("/{id:long}/rename", async (long id, SaveBlockRequest request, Blocks service, CancellationToken cancellationToken) =>
                Problems.From(await service.RenameAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("RenameBlock")
            .Produces<IReadOnlyList<BlockItem>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        blocks.MapPost("/{id:long}/delete", async (long id, Blocks service, CancellationToken cancellationToken) =>
                Problems.From(await service.RemoveAsync(id, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("DeleteBlock")
            .Produces<IReadOnlyList<BlockItem>>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static void MapApartmentEndpoints(RouteGroupBuilder apartments)
    {
        apartments.MapGet("/", async (
                DateOnly? asOf,
                bool? active,
                long? blockId,
                string? sort,
                string? dir,
                int? page,
                int? pageSize,
                Apartments service,
                CancellationToken cancellationToken) =>
                Problems.From(await service.ListAsync(asOf, active, blockId, sort, dir, page, pageSize, cancellationToken)))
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

        apartments.MapPost("/{id:long}/move", async (long id, MoveApartmentRequest request, Apartments service, CancellationToken cancellationToken) =>
                Problems.From(await service.MoveAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("MoveApartment")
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
