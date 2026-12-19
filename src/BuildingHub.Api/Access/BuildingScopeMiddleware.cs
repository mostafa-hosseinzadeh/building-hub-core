using System.Globalization;
using System.Security.Claims;
using BuildingHub.Api.Endpoints;
using BuildingHub.Application.Access;
using BuildingHub.Application.Billing;
using BuildingHub.Application.Common;
using BuildingHub.Application.Messaging;
using BuildingHub.Application.Tenancy;
using BuildingHub.Contracts.Errors;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Billing;
using BuildingHub.Domain.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BuildingHub.Api.Access;

/// <summary>Marks the endpoints under <c>/buildings/{route}/</c>, which work in one building.</summary>
internal sealed record BuildingScopeMetadata;

/// <summary>Marks the building endpoints that stay open while the building's subscription is unpaid (R-0026 FR-8): the
/// manager's subscription claims and tickets, and later the export.</summary>
internal sealed record AllowedWhenUnpaidMetadata;

/// <summary>What the request may do in its building, for the building session endpoint. <c>Subscription</c> is the
/// building's subscription today, for members.</summary>
internal sealed record BuildingAccess(
    TenantStatus Status,
    bool ReadOnly,
    SubscriptionStatus? Subscription = null,
    string? StatusReason = null,
    DateTimeOffset? ReadOnlyUntil = null)
{
    private const string ItemKey = "BuildingHub.BuildingAccess";

    public static BuildingAccess? Of(HttpContext context) => context?.Items[ItemKey] as BuildingAccess;

    public void Store(HttpContext context) => context.Items[ItemKey] = this;
}

/// <summary>
/// Enters the building named by the route (ADR 0020, R-0023). Runs after authentication and before authorization:
/// <list type="bullet">
/// <item>an old route that still redirects answers 308 to the same path under the building's current route (FR-4);</item>
/// <item>a building that does not exist, or that the user holds no role in, answers 404, so nobody learns which routes
/// exist (AC-4); the administrator enters every building, read-only (FR-5, AC-12);</item>
/// <item>a suspended building past its read-only period answers its members 403 <c>tenancy.building_suspended</c>,
/// with the suspension's <c>reason</c> (FR-10);</item>
/// <item>in an archived building, in a suspended one during its read-only period, and for the administrator without a
/// role in the building, every POST answers 403 <c>tenancy.building_read_only</c> (FR-5, FR-10);</item>
/// <item>once a building's subscription is unpaid past the grace days, every POST of its members answers 402
/// <c>billing.subscription_inactive</c>, but for the endpoints marked <see cref="AllowedWhenUnpaidMetadata"/> (R-0026
/// FR-8, AC-2);</item>
/// <item>an account whose mobile is not verified, once the platform bot is set up, answers 409
/// <c>tenancy.verification_required</c>: it verifies in the bot before it sees any building (ADR 0021 point 2).</item>
/// </list>
/// The user's roles in the building are added for this request only, so the role policies apply per building.
/// Anonymous requests pass through, and authorization answers them with 401.
/// </summary>
internal sealed class BuildingScopeMiddleware(RequestDelegate next)
{
    public const string RouteParameter = "route";

    public async Task InvokeAsync(
        HttpContext context,
        IAppDb db,
        TenantScope scope,
        UserRoles roles,
        MobileVerification verification,
        BillingStatus billing,
        IOptions<IdentityOptions> identity,
        IProblemDetailsService problems,
        TimeProvider clock)
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<BuildingScopeMetadata>() is null)
        {
            await next(context);
            return;
        }

        var route = (context.GetRouteValue(RouteParameter) as string ?? "").ToLowerInvariant();
        var tenant = await db.Tenants.AsNoTracking()
            .Where(t => t.Route == route)
            .Select(t => new { t.Id, t.Route, t.Status, t.StatusReason, t.ReadOnlyUntil })
            .SingleOrDefaultAsync(context.RequestAborted);
        if (tenant is null && await BuildingRoutes.FindRedirectAsync(db, route, context.RequestAborted) is { } current)
        {
            Redirect(context, route, current);
            return;
        }

        if (context.User.Identity?.IsAuthenticated != true
            || !long.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), CultureInfo.InvariantCulture, out var userId))
        {
            await next(context);
            return;
        }

        if (tenant is null)
        {
            await RefuseAsync(context, problems, StatusCodes.Status404NotFound, ErrorCodes.TenantBuildingNotFound, "No such building.");
            return;
        }

        scope.Enter(tenant.Id, tenant.Route);
        var held = await roles.GetAsync(userId, context.RequestAborted);
        var administrator = context.User.IsInRole(nameof(Role.Administrator));
        if (held.Count == 0 && !administrator)
        {
            await RefuseAsync(context, problems, StatusCodes.Status404NotFound, ErrorCodes.TenantBuildingNotFound, "No such building.");
            return;
        }

        if (await verification.IsRequiredAsync(userId, context.RequestAborted))
        {
            await RefuseAsync(context, problems, StatusCodes.Status409Conflict, ErrorCodes.VerificationRequired, "Verify your mobile in the platform bot first.");
            return;
        }

        var now = clock.GetUtcNow();
        if (Tenant.IsClosedAt(tenant.Status, tenant.ReadOnlyUntil, now) && !administrator)
        {
            await RefuseAsync(
                context,
                problems,
                StatusCodes.Status403Forbidden,
                ErrorCodes.BuildingSuspended,
                "The building is suspended.",
                new Dictionary<string, object?> { ["reason"] = tenant.StatusReason });
            return;
        }

        var readOnly = Tenant.IsReadOnlyAt(tenant.Status, tenant.ReadOnlyUntil, now) || held.Count == 0;
        if (readOnly && !IsRead(context))
        {
            await RefuseAsync(context, problems, StatusCodes.Status403Forbidden, ErrorCodes.BuildingReadOnly, "The building is read-only.");
            return;
        }

        SubscriptionStatus? subscription = null;
        if (held.Count > 0)
        {
            subscription = await billing.EvaluateAsync(tenant.Id, context.RequestAborted);
            if (subscription.IsReadOnly && !IsRead(context) && context.GetEndpoint()?.Metadata.GetMetadata<AllowedWhenUnpaidMetadata>() is null)
            {
                await RefuseAsync(context, problems, StatusCodes.Status402PaymentRequired, ErrorCodes.SubscriptionInactive, "The building's subscription is not paid.");
                return;
            }
        }

        var suspended = tenant.Status == TenantStatus.Suspended;
        new BuildingAccess(tenant.Status, readOnly, subscription, suspended ? tenant.StatusReason : null, suspended ? tenant.ReadOnlyUntil : null).Store(context);
        if (held.Count > 0)
        {
            var claimType = identity.Value.ClaimsIdentity.RoleClaimType;
            context.User.AddIdentity(new ClaimsIdentity(held.Select(r => new Claim(claimType, r.ToString())), "Building", null, claimType));
        }

        await next(context);
    }

    private static bool IsRead(HttpContext context) => HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method);

    /// <summary>308 keeps the method and body, so API clients repeat a POST at the new address (R-0023 FR-4).</summary>
    private static void Redirect(HttpContext context, string oldRoute, string currentRoute)
    {
        var prefix = $"{ApiRoutes.Prefix}/buildings/";
        var path = context.Request.Path.Value ?? "";
        var rest = path.Length >= prefix.Length + oldRoute.Length ? path[(prefix.Length + oldRoute.Length)..] : "";
        context.Response.StatusCode = StatusCodes.Status308PermanentRedirect;
        context.Response.Headers.Location = $"{context.Request.PathBase}{prefix}{currentRoute}{rest}{context.Request.QueryString}";
    }

    private static Task RefuseAsync(
        HttpContext context,
        IProblemDetailsService problems,
        int status,
        string code,
        string title,
        IReadOnlyDictionary<string, object?>? extensions = null)
    {
        context.Response.StatusCode = status;
        var problem = new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails =
            {
                Status = status,
                Title = title,
                Extensions = { ["code"] = code },
            },
        };
        foreach (var (key, value) in extensions ?? new Dictionary<string, object?>())
        {
            problem.ProblemDetails.Extensions[key] = value;
        }

        return problems.WriteAsync(problem).AsTask();
    }
}
