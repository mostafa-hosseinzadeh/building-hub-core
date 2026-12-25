using BuildingHub.Api.Access;

namespace BuildingHub.Api.Endpoints;

/// <summary>What the endpoints of the treasury and of charges have in common.</summary>
internal static class RecordEndpoints
{
    /// <summary>What reading one record of the money side has in common.</summary>
    public static RouteHandlerBuilder Reads<T>(this RouteHandlerBuilder endpoint, string name) => endpoint
        .RequirePolicy(Policies.ManagementRead)
        .WithName(name)
        .Produces<T>()
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>What every change by the active manager has in common.</summary>
    public static RouteHandlerBuilder Changes<T>(this RouteHandlerBuilder endpoint, string name) => endpoint
        .RequirePolicy(Policies.Management)
        .WithName(name)
        .Produces<T>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

    /// <summary>A change that posts an entry, once per key.</summary>
    public static RouteHandlerBuilder Posts<T>(this RouteHandlerBuilder endpoint, string name) =>
        endpoint.Changes<T>(name).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
}
