using BuildingHub.Api.Access;
using BuildingHub.Api.Hosting;
using BuildingHub.Application.Buildings;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Errors;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Api.Endpoints;

internal static class BuildingEndpoints
{
    public static RouteGroupBuilder MapBuildingEndpoints(this RouteGroupBuilder api)
    {
        var building = api.MapGroup("/building").WithTags("Building");

        building.MapPost("/setup", async (SetupRequest request, SetupCode setupCode, IAppDb db, SetupBuilding setup, CancellationToken cancellationToken) =>
            {
                // An installed system refuses a second building whatever code is sent (R-0001 AC-1).
                if (await db.Buildings.AnyAsync(cancellationToken))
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

        building.MapGet("/", async (IAppDb db, CancellationToken cancellationToken) =>
                await db.Buildings.AsNoTracking()
                    .Select(b => new BuildingResponse(
                        b.Name,
                        b.Address,
                        b.TimeZone,
                        b.FiscalYearStartMonth,
                        b.FiscalYearStartDay,
                        b.GoLiveDate,
                        b.DefaultCurrencyUnit == Domain.Buildings.CurrencyUnit.Irt ? CurrencyUnit.Irt : CurrencyUnit.Irr,
                        b.DefaultDigits == Domain.Buildings.DigitStyle.Persian ? DigitStyle.Persian : DigitStyle.Western,
                        b.IsLive))
                    .SingleOrDefaultAsync(cancellationToken) is { } response
                    ? Results.Ok(response)
                    : Problems.Of(ErrorCodes.BuildingNotSetUp))
            .RequireAuthorization(Policies.Authenticated)
            .WithName("GetBuilding")
            .Produces<BuildingResponse>()
            .ProducesProblem(StatusCodes.Status409Conflict);

        return building;
    }
}
