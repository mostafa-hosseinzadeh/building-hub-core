using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace BuildingHub.Web.Client.Tests;

/// <summary>A recorded request: method, path after the API prefix (with query), body, and the CSRF and idempotency headers.</summary>
public sealed record FakeRequest(string Method, string Path, string? Body, string? Csrf, string? IdempotencyKey = null);

/// <summary>
/// Answers the client's HTTP calls in tests. Routes are "METHOD path" after <c>api/buildinghub/v1/</c>, matched on the
/// path without its query unless the route itself has one; the latest route added wins. Unknown routes answer 404.
/// </summary>
public sealed class FakeApi : HttpMessageHandler
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);
    private readonly List<(string Route, Func<FakeRequest, Task<HttpResponseMessage>> Answer)> _routes = [];

    public List<FakeRequest> Requests { get; } = [];

    public FakeApi On(string route, Func<FakeRequest, HttpResponseMessage> answer) => OnAsync(route, r => Task.FromResult(answer(r)));

    /// <summary>An answer that arrives later, such as one a test releases.</summary>
    public FakeApi OnAsync(string route, Func<FakeRequest, Task<HttpResponseMessage>> answer)
    {
        _routes.Insert(0, (route, answer));
        return this;
    }

    public FakeApi Json(string route, object? body, HttpStatusCode status = HttpStatusCode.OK) => On(route, _ => Respond(body, status));

    public FakeApi Problem(string route, HttpStatusCode status, string code, params (string Field, string Code)[] errors) =>
        On(route, _ => ProblemResponse(status, code, errors));

    public static HttpResponseMessage Respond(object? body, HttpStatusCode status = HttpStatusCode.OK) =>
        body is null ? new(status) : new(status) { Content = JsonContent.Create(body, options: WebJson) };

    public static HttpResponseMessage ProblemResponse(HttpStatusCode status, string code, params (string Field, string Code)[] errors)
    {
        var problem = new
        {
            type = "about:blank",
            title = code,
            status = (int)status,
            code,
            correlationId = "c0ffee",
            errors = errors.Select(e => new { field = e.Field, code = e.Code }).ToArray(),
        };
        var response = new HttpResponseMessage(status) { Content = JsonContent.Create(problem, options: WebJson) };
        response.Content.Headers.ContentType = new("application/problem+json");
        return response;
    }

    public IEnumerable<FakeRequest> Posts(string path) => Requests.Where(r => r.Method == "POST" && r.Path == path);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.PathAndQuery.TrimStart('/');
        const string prefix = "api/buildinghub/v1/";
        path = path.StartsWith(prefix, StringComparison.Ordinal) ? path[prefix.Length..] : path;
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var csrf = request.Headers.TryGetValues("X-CSRF", out var values) ? values.First() : null;
        var key = request.Headers.TryGetValues("Idempotency-Key", out var keys) ? keys.First() : null;
        var recorded = new FakeRequest(request.Method.Method, path, body, csrf, key);
        Requests.Add(recorded);
        var bare = path.Split('?')[0];
        foreach (var (route, answer) in _routes)
        {
            var space = route.IndexOf(' ', StringComparison.Ordinal);
            var (method, target) = (route[..space], route[(space + 1)..]);
            if (method == recorded.Method && (target == path || (!target.Contains('?', StringComparison.Ordinal) && target == bare)))
            {
                return await answer(recorded);
            }
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }
}
