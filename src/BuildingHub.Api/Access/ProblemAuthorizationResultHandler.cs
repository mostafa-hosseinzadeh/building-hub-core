using BuildingHub.Contracts.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Authorization.Policy;

namespace BuildingHub.Api.Access;

/// <summary>Answers authorization failures with RFC 9457 problems instead of cookie redirects: 401 when not signed in,
/// 403 with a code saying why otherwise.</summary>
internal sealed class ProblemAuthorizationResultHandler(IProblemDetailsService problems) : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(authorizeResult);
        if (!authorizeResult.Challenged && !authorizeResult.Forbidden)
        {
            await _default.HandleAsync(next, context, policy, authorizeResult);
            return;
        }

        var failed = authorizeResult.AuthorizationFailure?.FailedRequirements.ToList() ?? [];
        var (status, code) = authorizeResult.Challenged
            ? (StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized)
            : failed.OfType<TotpCompleteRequirement>().Any()
                ? (StatusCodes.Status403Forbidden, ErrorCodes.TotpEnrolmentRequired)
                : failed.OfType<RolesAuthorizationRequirement>().Any()
                    ? (StatusCodes.Status403Forbidden, ErrorCodes.ForbiddenRole)
                    : (StatusCodes.Status403Forbidden, ErrorCodes.Forbidden);

        context.Response.StatusCode = status;
        await problems.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails =
            {
                Status = status,
                Title = status == StatusCodes.Status401Unauthorized ? "Sign in first." : "Not allowed.",
                Extensions = { ["code"] = code },
            },
        });
    }
}
