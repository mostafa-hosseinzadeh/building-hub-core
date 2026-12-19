using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingHub.Contracts.Errors;

namespace BuildingHub.Web.Client.Api;

/// <summary>
/// The client's only way to the server (FE-02, FE-12). Adds the antiforgery header to every POST, ends each call after
/// a timeout, retries reads on transient failures, and turns RFC 9457 problems into <see cref="ApiProblem"/>. Routes
/// are grouped by area in the partial files next to this one.
/// </summary>
public sealed partial class ApiClient(HttpClient http)
{
    public const string Prefix = "api/buildinghub/v1/";

    private const string AntiforgeryHeader = "X-CSRF";
    private const string CorrelationHeader = "X-Correlation-Id";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Delays before the second and third attempt of a read; writes are never repeated (FE-13).</summary>
    private static readonly TimeSpan[] ReadRetryDelays = [TimeSpan.FromMilliseconds(400), TimeSpan.FromMilliseconds(1500)];

    /// <summary>How long one attempt may take before the page says so instead of waiting on.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>The route of the building the client works in; calls of one building go under it (ADR 0020).</summary>
    public string? BuildingRoute { get; set; }

    /// <summary>The token from the last <c>GET access/session</c>; it changes when the user signs in or out.</summary>
    public string? AntiforgeryToken { get; set; }

    /// <summary>A path inside the building entered: <c>buildings/{route}/{path}</c>.</summary>
    private string InBuilding(string path)
    {
        var route = BuildingRoute ?? throw new InvalidOperationException("No building is entered.");
        var root = "buildings/" + Uri.EscapeDataString(route);
        return path.Length == 0 ? root : root + "/" + path;
    }

    private Task<ApiResult<T>> GetAsync<T>(string path, CancellationToken cancellationToken = default) =>
        SendAsync<T>(() => new HttpRequestMessage(HttpMethod.Get, Prefix + path), retry: true, cancellationToken);

    private Task<ApiResult<T>> PostAsync<T>(string path, object? body = null, CancellationToken cancellationToken = default) =>
        SendAsync<T>(
            () =>
            {
                var request = new HttpRequestMessage(HttpMethod.Post, Prefix + path)
                {
                    Content = JsonContent.Create(body ?? new { }, options: Json),
                };
                if (AntiforgeryToken is { } token)
                {
                    request.Headers.Add(AntiforgeryHeader, token);
                }

                return request;
            },
            retry: false,
            cancellationToken);

    private async Task<ApiResult<T>> SendAsync<T>(Func<HttpRequestMessage> create, bool retry, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            var result = await SendOnceAsync<T>(create, cancellationToken);
            var transient = result.Problem is { } p && (p.Code is ClientCodes.Network or ClientCodes.Timeout || p.Status is 502 or 503 or 504);
            if (!retry || !transient || attempt >= ReadRetryDelays.Length || cancellationToken.IsCancellationRequested)
            {
                return result;
            }

            await Task.Delay(ReadRetryDelays[attempt], cancellationToken);
        }
    }

    private async Task<ApiResult<T>> SendOnceAsync<T>(Func<HttpRequestMessage> create, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            using var request = create();
            using var response = await http.SendAsync(request, timeout.Token);
            if (response.IsSuccessStatusCode)
            {
                if (typeof(T) == typeof(NoContent))
                {
                    return ApiResult.Success<T>(default!);
                }

                var value = await response.Content.ReadFromJsonAsync<T>(Json, timeout.Token);
                return value is null
                    ? ApiResult.Failure<T>(ApiProblem.Client(ClientCodes.InvalidResponse))
                    : ApiResult.Success<T>(value);
            }

            return ApiResult.Failure<T>(await ReadProblemAsync(response, timeout.Token));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ApiResult.Failure<T>(ApiProblem.Client(ClientCodes.Timeout));
        }
        catch (HttpRequestException)
        {
            return ApiResult.Failure<T>(ApiProblem.Client(ClientCodes.Network));
        }
        catch (JsonException)
        {
            return ApiResult.Failure<T>(ApiProblem.Client(ClientCodes.InvalidResponse));
        }
    }

    private static async Task<ApiProblem> ReadProblemAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var status = (int)response.StatusCode;
        var correlationId = response.Headers.TryGetValues(CorrelationHeader, out var ids) ? ids.FirstOrDefault() : null;
        ProblemBody? body = null;
        if (response.Content.Headers.ContentType?.MediaType is "application/problem+json" or "application/json")
        {
            try
            {
                body = await response.Content.ReadFromJsonAsync<ProblemBody>(Json, cancellationToken);
            }
            catch (JsonException)
            {
                // A body that is not a problem: fall back to the status code below.
            }
        }

        var code = string.IsNullOrEmpty(body?.Code) ? ErrorCodes.ForStatus(status == 0 ? (int)HttpStatusCode.InternalServerError : status) : body.Code;
        return new ApiProblem(status, code, body?.Errors ?? [], body?.CorrelationId ?? correlationId, body?.Reason);
    }

    private static string Query(params (string Name, object? Value)[] values)
    {
        var parts = values
            .Where(v => v.Value is not null)
            .Select(v => v.Name + "=" + Uri.EscapeDataString(v.Value switch
            {
                DateOnly date => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                bool flag => flag ? "true" : "false",
                IFormattable formattable => formattable.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
                var other => other!.ToString()!,
            }))
            .ToList();
        return parts.Count == 0 ? string.Empty : "?" + string.Join('&', parts);
    }

    /// <summary><c>Reason</c> is the suspension reason of <c>tenancy.building_suspended</c> (R-0023 FR-10).</summary>
    private sealed record ProblemBody(string? Code, string? CorrelationId, IReadOnlyList<FieldError>? Errors, string? Reason);
}
