using BuildingHub.Api.Access;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Access;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Api.Endpoints;

/// <summary>The signed-in user's place in one building, and the building's auditors (R-0004, ADR 0020).</summary>
internal static class BuildingAccessEndpoints
{
    public static RouteGroupBuilder MapBuildingAccessEndpoints(this RouteGroupBuilder building)
    {
        var access = building.MapGroup("/access").WithTags("Access");

        access.MapGet("/session", async (IRequestContext request, ITenantContext tenant, IAppDb db, CancellationToken cancellationToken) =>
            {
                var name = await db.Buildings.AsNoTracking().Select(b => b.Name).SingleOrDefaultAsync(cancellationToken) ?? "";
                var roles = request.Roles
                    .Where(r => r != Domain.Access.Role.Administrator)
                    .Order()
                    .Select(r => Enum.Parse<Role>(r.ToString()))
                    .ToList();
                return TypedResults.Ok(new BuildingSessionResponse(tenant.Route!, name, roles));
            })
            // Like the platform session, readable before TOTP enrolment: the client needs the roles to lead there.
            .RequireAuthorization(Policies.SignedIn)
            .WithName("GetBuildingSession")
            .Produces<BuildingSessionResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        AccountEndpoints.MapRoleAssignments(access.MapGroup("/role-assignments"), Policies.BuildingConfiguration, "Building");
        return access;
    }
}
