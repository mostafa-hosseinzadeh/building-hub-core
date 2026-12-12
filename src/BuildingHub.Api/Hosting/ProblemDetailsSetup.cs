using BuildingHub.Contracts.Errors;
using Microsoft.AspNetCore.Diagnostics;

namespace BuildingHub.Api.Hosting;

/// <summary>RFC 9457 for every error, with the stable <c>code</c> and <c>correlationId</c> members (ERR-01 to ERR-03, API-04).</summary>
internal static class ProblemDetailsSetup
{
    public static IServiceCollection AddBuildingHubProblemDetails(this IServiceCollection services)
    {
        services.AddProblemDetails();
        services.AddOptions<ProblemDetailsOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            var typeBaseUrl = (configuration["App:ErrorTypeBaseUrl"] ?? "https://buildinghub.example/errors").TrimEnd('/');
            options.CustomizeProblemDetails = context => Customize(context, typeBaseUrl);
        });
        return services;
    }

    private static void Customize(ProblemDetailsContext context, string typeBaseUrl)
    {
        var problem = context.ProblemDetails;
        var status = problem.Status ?? StatusCodes.Status500InternalServerError;
        var code = problem.Extensions.TryGetValue("code", out var given) && given is string text
            ? text
            : ErrorCodes.ForStatus(status);

        problem.Status = status;
        problem.Type = $"{typeBaseUrl}/{code}";
        problem.Instance ??= context.HttpContext.Request.Path;
        problem.Extensions["code"] = code;
        problem.Extensions["correlationId"] = CorrelationIdMiddleware.Get(context.HttpContext);
        problem.Extensions.Remove("traceId");

        // Unexpected failures never reveal internals outside Development (ERR-02).
        var isUnexpected = context.Exception is not null
            || context.HttpContext.Features.Get<IExceptionHandlerFeature>() is not null;
        if (isUnexpected && !context.HttpContext.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment())
        {
            problem.Title = "An unexpected error occurred.";
            problem.Detail = null;
            problem.Extensions.Remove("exception");
        }
    }
}
