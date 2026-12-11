using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingHub.Integration.Tests.Infrastructure;

namespace BuildingHub.Integration.Tests.Api;

public sealed class RateLimitTests
{
    [Fact]
    public async Task Requests_over_the_limit_get_429_with_retry_after()
    {
        await using var factory = new ApiFactory(
            ApiFactory.UnreachableDatabase,
            new Dictionary<string, string?> { ["RateLimiting:ApiPermitsPerMinute"] = "2" });
        using var client = factory.CreateClient();
        var info = new Uri("/api/buildinghub/v1/system/info", UriKind.Relative);
        var token = TestContext.Current.CancellationToken;

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(info, token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(info, token)).StatusCode);
        var limited = await client.GetAsync(info, token);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        var problem = await limited.Content.ReadFromJsonAsync<JsonElement>(token);
        Assert.Equal("http.too_many_requests", problem.GetProperty("code").GetString());

        // Health checks are not limited.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri("/health/live", UriKind.Relative), token)).StatusCode);
    }
}
