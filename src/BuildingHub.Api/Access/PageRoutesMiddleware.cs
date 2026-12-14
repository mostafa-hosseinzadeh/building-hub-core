using BuildingHub.Api.Endpoints;
using BuildingHub.Application.Common;
using BuildingHub.Application.Tenancy;
using BuildingHub.Domain.Tenancy;

namespace BuildingHub.Api.Access;

/// <summary>
/// Page addresses the client cannot handle itself (R-0023): a page under an old building route answers 301 to the same
/// page under the building's current route (FR-4, AC-3), and the installation wizard's page answers 404 once the wizard
/// is closed (FR-1, AC-1). Only page requests whose first segment could be a route are looked up; the API, health
/// checks and the client's files pass straight through.
/// </summary>
internal sealed class PageRoutesMiddleware(RequestDelegate next)
{
    private const string SetupPage = "setup";

    public async Task InvokeAsync(HttpContext context, IAppDb db, Installation installation, IConfiguration configuration)
    {
        if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
        {
            await next(context);
            return;
        }

        var path = context.Request.Path.Value ?? "";
        if (path.Length < 2)
        {
            await next(context);
            return;
        }

        var end = path.IndexOf('/', 1);
        var first = (end < 0 ? path[1..] : path[1..end]).ToLowerInvariant();
        if (first == SetupPage && !await installation.IsWizardOpenAsync(TenancyEndpoints.WizardEnabled(configuration), context.RequestAborted))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (Tenant.LooksLikeRoute(first) && await BuildingRoutes.FindRedirectAsync(db, first, context.RequestAborted) is { } current)
        {
            var rest = end < 0 ? "" : path[end..];
            context.Response.StatusCode = StatusCodes.Status301MovedPermanently;
            context.Response.Headers.Location = $"{context.Request.PathBase}/{current}{rest}{context.Request.QueryString}";
            return;
        }

        await next(context);
    }
}
