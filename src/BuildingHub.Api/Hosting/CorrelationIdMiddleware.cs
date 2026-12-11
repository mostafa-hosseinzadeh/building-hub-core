using System.Diagnostics;
using System.Text.RegularExpressions;
using Serilog.Context;

namespace BuildingHub.Api.Hosting;

/// <summary>
/// Gives every request a correlation ID: the caller's <c>X-Correlation-Id</c> when it is safe, otherwise the trace ID.
/// It is returned in the response header, in every error body and on every log line.
/// </summary>
internal sealed partial class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-Id";
    private const string ItemKey = "BuildingHub.CorrelationId";

    public static string Get(HttpContext context) =>
        context.Items.TryGetValue(ItemKey, out var value) && value is string id ? id : context.TraceIdentifier;

    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[HeaderName].ToString();
        var id = SafeId().IsMatch(incoming)
            ? incoming
            : Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;

        context.Items[ItemKey] = id;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = id;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty("CorrelationId", id))
        {
            await next(context);
        }
    }

    [GeneratedRegex("^[A-Za-z0-9._-]{8,64}$", RegexOptions.None, matchTimeoutMilliseconds: 100)]
    private static partial Regex SafeId();
}
