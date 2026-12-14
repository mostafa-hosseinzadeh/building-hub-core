using System.Globalization;
using System.Security.Claims;
using BuildingHub.Application.Access;
using BuildingHub.Application.Common;
using BuildingHub.Application.Tenancy;
using BuildingHub.Contracts.Errors;
using BuildingHub.Domain.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BuildingHub.Api.Access;

/// <summary>Marks the endpoints under <c>/buildings/{route}/</c>, which work in one building.</summary>
internal sealed record BuildingScopeMetadata;

/// <summary>
/// Enters the building named by the route (ADR 0020, R-0023 AC-4). Runs after authentication and before authorization:
/// it finds the building by its route, checks that the signed-in user holds a role in it, and adds those roles to the
/// user for this request only, so the role policies apply per building. A building that does not exist, is not active,
/// or that the user does not belong to gets the same 404, so nobody learns which routes exist. Anonymous requests pass
/// through, and authorization answers them with 401.
/// </summary>
internal sealed class BuildingScopeMiddleware(RequestDelegate next)
{
    public const string RouteParameter = "route";

    public async Task InvokeAsync(HttpContext context, IAppDb db, TenantScope scope, UserRoles roles, IOptions<IdentityOptions> identity, IProblemDetailsService problems)
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<BuildingScopeMetadata>() is null
            || context.User.Identity?.IsAuthenticated != true
            || !long.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), CultureInfo.InvariantCulture, out var userId))
        {
            await next(context);
            return;
        }

        var route = (context.GetRouteValue(RouteParameter) as string ?? "").ToLowerInvariant();
        var tenant = await db.Tenants.AsNoTracking()
            .Where(t => t.Route == route && t.Status == TenantStatus.Active)
            .Select(t => new { t.Id, t.Route })
            .SingleOrDefaultAsync(context.RequestAborted);
        if (tenant is not null)
        {
            scope.Enter(tenant.Id, tenant.Route);
            var held = await roles.GetAsync(userId, context.RequestAborted);
            if (held.Count > 0)
            {
                var claimType = identity.Value.ClaimsIdentity.RoleClaimType;
                context.User.AddIdentity(new ClaimsIdentity(held.Select(r => new Claim(claimType, r.ToString())), "Building", null, claimType));
                await next(context);
                return;
            }
        }

        context.Response.StatusCode = StatusCodes.Status404NotFound;
        await problems.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails =
            {
                Status = StatusCodes.Status404NotFound,
                Title = "No such building.",
                Extensions = { ["code"] = ErrorCodes.TenantBuildingNotFound },
            },
        });
    }
}
