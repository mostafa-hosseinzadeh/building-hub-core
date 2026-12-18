using BuildingHub.Api.Endpoints;
using BuildingHub.Contracts.Errors;
using Microsoft.AspNetCore.Antiforgery;

namespace BuildingHub.Api.Access;

/// <summary>Every API POST carries the antiforgery token from <c>GET access/session</c> in the <c>X-CSRF</c> header
/// (docs/security/README.md). Runs after authentication, because the token is bound to the signed-in user.</summary>
internal sealed class AntiforgeryMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IAntiforgery antiforgery, IProblemDetailsService problems)
    {
        // Only requests that reached a POST endpoint: unknown routes and wrong methods keep their 404 and 405 problems.
        if (HttpMethods.IsPost(context.Request.Method)
            && context.Request.Path.StartsWithSegments(ApiRoutes.Prefix, StringComparison.OrdinalIgnoreCase)
            && context.GetEndpoint()?.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains(HttpMethods.Post) == true
            // The messenger's webhook carries no browser session; its secret path segment is checked instead.
            && context.GetEndpoint()?.Metadata.GetMetadata<IAntiforgeryMetadata>()?.RequiresValidation != false)
        {
            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await problems.WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = context,
                    ProblemDetails =
                    {
                        Status = StatusCodes.Status400BadRequest,
                        Title = "The antiforgery token is missing or out of date. Read the session again.",
                        Extensions = { ["code"] = ErrorCodes.AntiforgeryFailed },
                    },
                });
                return;
            }
        }

        await next(context);
    }
}
