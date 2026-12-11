using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingHub.Integration.Tests.Infrastructure;

namespace BuildingHub.Integration.Tests.Api;

/// <summary>Every error is RFC 9457 with <c>code</c> and <c>correlationId</c> (docs/api/README.md, ERR-01 to ERR-03).</summary>
public sealed class ErrorFormatTests : IAsyncLifetime
{
    private readonly ApiFactory _factory = new(ApiFactory.UnreachableDatabase);
    private HttpClient _client = null!;

    public ValueTask InitializeAsync()
    {
        _client = _factory.CreateClient();
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Unknown_api_route_is_a_404_problem()
    {
        var response = await _client.GetAsync(new Uri("/api/buildinghub/v1/nothing/here", UriKind.Relative), TestContext.Current.CancellationToken);

        var problem = await AssertProblemAsync(response, HttpStatusCode.NotFound, "http.not_found");
        Assert.Equal("/api/buildinghub/v1/nothing/here", problem.GetProperty("instance").GetString());
        Assert.Equal("https://buildinghub.example/errors/http.not_found", problem.GetProperty("type").GetString());
    }

    [Fact]
    public async Task Wrong_method_is_a_405_problem()
    {
        var response = await _client.PostAsync(new Uri("/api/buildinghub/v1/system/info", UriKind.Relative), null, TestContext.Current.CancellationToken);

        await AssertProblemAsync(response, HttpStatusCode.MethodNotAllowed, "http.method_not_allowed");
    }

    [Fact]
    public async Task Unhandled_exception_is_a_500_problem_without_internals()
    {
        var response = await _client.GetAsync(new Uri(ApiFactory.TestOnlyPaths.Throw, UriKind.Relative), TestContext.Current.CancellationToken);

        var problem = await AssertProblemAsync(response, HttpStatusCode.InternalServerError, "server.error");
        var body = problem.GetRawText();
        Assert.DoesNotContain("secret internal detail", body, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", body, StringComparison.Ordinal);
        Assert.False(problem.TryGetProperty("exception", out _));
    }

    [Fact]
    public async Task Bad_request_without_body_becomes_a_validation_problem()
    {
        var response = await _client.GetAsync(new Uri(ApiFactory.TestOnlyPaths.BadRequest, UriKind.Relative), TestContext.Current.CancellationToken);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation.invalid_request");
    }

    [Fact]
    public async Task Correlation_id_from_the_caller_is_kept_when_safe()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/buildinghub/v1/nothing");
        request.Headers.Add("X-Correlation-Id", "client-abc-12345");

        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        var problem = await AssertProblemAsync(response, HttpStatusCode.NotFound, "http.not_found");
        Assert.Equal("client-abc-12345", problem.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task Unsafe_correlation_id_is_replaced()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/buildinghub/v1/nothing");
        request.Headers.Add("X-Correlation-Id", "<script>");

        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        var problem = await AssertProblemAsync(response, HttpStatusCode.NotFound, "http.not_found");
        Assert.NotEqual("<script>", problem.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task System_info_returns_version_and_source_link()
    {
        var info = await _client.GetFromJsonAsync<JsonElement>(new Uri("/api/buildinghub/v1/system/info", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.False(string.IsNullOrEmpty(info.GetProperty("version").GetString()));
        Assert.StartsWith("https://", info.GetProperty("sourceCodeUrl").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Security_headers_are_on_every_response()
    {
        var response = await _client.GetAsync(new Uri("/api/buildinghub/v1/system/info", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Contains("default-src 'self'", response.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
    }

    private static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Equal((int)status, problem.GetProperty("status").GetInt32());
        Assert.Equal(code, problem.GetProperty("code").GetString());
        var correlationId = problem.GetProperty("correlationId").GetString();
        Assert.False(string.IsNullOrEmpty(correlationId));
        Assert.Equal(correlationId, response.Headers.GetValues("X-Correlation-Id").Single());
        return problem;
    }
}
