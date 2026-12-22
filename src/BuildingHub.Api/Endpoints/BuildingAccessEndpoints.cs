using BuildingHub.Api.Access;
using BuildingHub.Application.Common;
using BuildingHub.Application.Files;
using BuildingHub.Contracts.Access;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Api.Endpoints;

/// <summary>The signed-in user's place in one building, and the building's auditors (R-0004, ADR 0020).</summary>
internal static class BuildingAccessEndpoints
{
    public static RouteGroupBuilder MapBuildingAccessEndpoints(this RouteGroupBuilder building)
    {
        var access = building.MapGroup("/access").WithTags("Access");

        access.MapGet("/session", async (HttpContext context, IRequestContext request, ITenantContext tenant, IAppDb db, StoredFiles files, CancellationToken cancellationToken) =>
            {
                var place = BuildingAccess.Of(context)!;
                var name = await db.Buildings.AsNoTracking().Select(b => b.Name).SingleOrDefaultAsync(cancellationToken) ?? "";
                var roles = request.Roles
                    .Where(r => r != Domain.Access.Role.Administrator)
                    .Order()
                    .Select(r => Enum.Parse<Role>(r.ToString()))
                    .ToList();
                var notice = place.Subscription is { } subscription
                    ? Application.Billing.BillingStatus.Notice(subscription, request.Roles.Contains(Domain.Access.Role.Manager))
                    : null;
                return TypedResults.Ok(new BuildingSessionResponse(
                    tenant.Route!,
                    name,
                    roles,
                    Enum.Parse<Contracts.Tenancy.BuildingStatus>(place.Status.ToString()),
                    place.ReadOnly,
                    notice,
                    place.StatusReason,
                    place.ReadOnlyUntil,
                    await files.MaxSizeAsync(tenant.TenantId, cancellationToken)));
            })
            // Like the platform session, readable before TOTP enrolment: the client needs the roles to lead there.
            .RequireAuthorization(Policies.SignedIn)
            .WithName("GetBuildingSession")
            .Produces<BuildingSessionResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        AccountEndpoints.MapBuildingRoleAssignments(access.MapGroup("/role-assignments"));
        return access;
    }
}
