using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Tenancy;

/// <summary>
/// Building routes (R-0023 FR-3, FR-4): the manager sets the first route once; the administrator changes it, and the
/// old route then redirects to the building's current one until the administrator removes the redirect. Every route a
/// building holds or held has a row in <c>Tenancy.TenantRoute</c>; one unique index over the rows in use keeps a
/// route, old or current, with one building. Changes are audited in the building's own chain, so its manager sees
/// what the administrator did.
/// </summary>
public sealed class BuildingRoutes(IAppDb db, AuditLog audit, TenantScope scope, IRequestContext request, TimeProvider clock)
{
    /// <summary>The unique index on current routes.</summary>
    public const string CurrentRouteIndex = "IX_Tenant_Route";

    /// <summary>The unique index on routes in use, current or redirecting.</summary>
    public const string RouteInUseIndex = "IX_TenantRoute_Route";

    /// <summary>Sets the building's first route, by its active manager (R-0023 FR-3, AC-2). A building the user does
    /// not manage is not found, whether it exists or not.</summary>
    public async Task<Result<RouteResponse>> SetFirstAsync(long tenantId, RouteRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var userId = request.UserId;
        var manages = await db.ManagementTerms.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(t => t.TenantId == tenantId && t.UserId == userId && t.EndedAt == null, cancellationToken);
        if (!manages)
        {
            return new DomainError(TenantErrors.BuildingNotFound);
        }

        return await SaveAsync(
            tenantId,
            async (tenant, token) =>
            {
                if (tenant.Status == TenantStatus.Suspended)
                {
                    return new DomainError(TenantErrors.BuildingSuspended);
                }

                if (tenant.IsReadOnlyAt(clock.GetUtcNow()))
                {
                    return new DomainError(TenantErrors.BuildingReadOnly);
                }

                var set = tenant.SetFirstRoute(input.Route);
                if (!set.IsSuccess)
                {
                    return set;
                }

                if (await IsTakenAsync(db, set.Value, tenantId, token))
                {
                    return new DomainError(TenantErrors.RouteTaken, "route");
                }

                db.TenantRoutes.Add(TenantRoute.Record(tenantId, set.Value));
                audit.Record("tenancy.route_set", nameof(Tenant), tenantId, new { Route = set.Value });
                return set;
            },
            cancellationToken);
    }

    /// <summary>Gives the building a new route, by the administrator (R-0023 FR-4); the old one keeps redirecting.
    /// Going back to a route of the same building that still redirects takes it up again.</summary>
    public Task<Result<RouteResponse>> ChangeAsync(long tenantId, RouteRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return SaveAsync(tenantId, (tenant, token) => ChangeInScopeAsync(tenant, input.Route, token), cancellationToken);
    }

    /// <summary>The change of <see cref="ChangeAsync"/> for a use case that runs it in its own transaction, in the
    /// building's scope (an approved route-change ticket, R-0024 AC-1). The caller saves, and turns a unique violation
    /// into <see cref="TenantErrors.RouteTaken"/> with <see cref="IsRouteTaken"/>.</summary>
    public async Task<Result<string>> ChangeInScopeAsync(Tenant tenant, string? route, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        var old = tenant.Route;
        var changed = tenant.ChangeRoute(route);
        if (!changed.IsSuccess)
        {
            return changed;
        }

        if (await IsTakenAsync(db, changed.Value, tenant.Id, cancellationToken))
        {
            return new DomainError(TenantErrors.RouteTaken, "route");
        }

        if (!await db.TenantRoutes.AnyAsync(r => r.TenantId == tenant.Id && r.Route == changed.Value && r.RedirectRemovedAt == null, cancellationToken))
        {
            db.TenantRoutes.Add(TenantRoute.Record(tenant.Id, changed.Value));
        }

        audit.Record("tenancy.route_changed", nameof(Tenant), tenant.Id, new { From = old, To = changed.Value });
        return changed;
    }

    /// <summary>Checks a route the building could change to, without changing anything: valid, not its current route,
    /// and not held by another building (R-0023 FR-3); a route-change ticket asks for it (R-0024 FR-3).</summary>
    public static async Task<Result<string>> CheckChangeAsync(IAppDb db, long tenantId, string? currentRoute, string? route, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var checkedRoute = Tenant.NormalizeRoute(route, "route");
        if (!checkedRoute.IsSuccess)
        {
            return checkedRoute;
        }

        if (checkedRoute.Value == currentRoute)
        {
            return new DomainError(TenantErrors.RouteUnchanged, "route");
        }

        return await IsTakenAsync(db, checkedRoute.Value, tenantId, cancellationToken)
            ? new DomainError(TenantErrors.RouteTaken, "route")
            : checkedRoute;
    }

    /// <summary>Removes the redirect of an old route, by the administrator (R-0023 FR-4); the route is free again.</summary>
    public Task<Result<RouteResponse>> RemoveRedirectAsync(long tenantId, RouteRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var route = input.Route?.Trim().ToLowerInvariant() ?? "";
        return SaveAsync(
            tenantId,
            async (tenant, token) =>
            {
                var redirect = route == tenant.Route
                    ? null
                    : await db.TenantRoutes.SingleOrDefaultAsync(r => r.TenantId == tenantId && r.Route == route && r.RedirectRemovedAt == null, token);
                if (redirect is null)
                {
                    return new DomainError(TenantErrors.RedirectNotFound);
                }

                redirect.RemoveRedirect(clock.GetUtcNow());
                audit.Record("tenancy.redirect_removed", nameof(Tenant), tenantId, new { Route = route, RedirectedTo = tenant.Route });
                return tenant.Route!;
            },
            cancellationToken);
    }

    /// <summary>The current route an old <paramref name="route"/> redirects to, or null when it does not redirect.</summary>
    public static Task<string?> FindRedirectAsync(IAppDb db, string route, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        return (from r in db.TenantRoutes.AsNoTracking()
                join t in db.Tenants.AsNoTracking() on r.TenantId equals t.Id
                where r.Route == route && r.RedirectRemovedAt == null && t.Route != null && t.Route != route
                select t.Route).FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>True when another building than <paramref name="tenantId"/> holds <paramref name="route"/>, as its
    /// current route or as a redirect.</summary>
    public static Task<bool> IsTakenAsync(IAppDb db, string route, long? tenantId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.TenantRoutes.AnyAsync(r => r.Route == route && r.RedirectRemovedAt == null && r.TenantId != tenantId, cancellationToken);
    }

    /// <summary>True when a save failed because another building took the route at the same moment.</summary>
    public static bool IsRouteTaken(IAppDb db, DbUpdateException exception)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.IsUniqueViolation(exception, CurrentRouteIndex) || db.IsUniqueViolation(exception, RouteInUseIndex);
    }

    /// <summary>Loads the building, applies <paramref name="change"/> in the building's scope (so its audit events
    /// join the building's chain) and saves, in one transaction.</summary>
    private async Task<Result<RouteResponse>> SaveAsync(
        long tenantId,
        Func<Tenant, CancellationToken, Task<Result<string>>> change,
        CancellationToken cancellationToken)
    {
        try
        {
            return await db.InTransactionAsync<RouteResponse>(
                async token =>
                {
                    var tenant = await db.Tenants.SingleOrDefaultAsync(t => t.Id == tenantId, token);
                    if (tenant is null)
                    {
                        return new DomainError(ErrorCodes.NotFound);
                    }

                    scope.Enter(tenant.Id, tenant.Route);
                    var changed = await change(tenant, token);
                    if (!changed.IsSuccess)
                    {
                        return Result.Failure<RouteResponse>(changed.Errors);
                    }

                    await db.SaveAsync(token);
                    return new RouteResponse(tenant.Id, changed.Value);
                },
                cancellationToken);
        }
        catch (DbUpdateException e) when (IsRouteTaken(db, e))
        {
            return new DomainError(TenantErrors.RouteTaken, "route");
        }
    }
}
