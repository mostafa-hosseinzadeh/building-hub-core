using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingHub.Architecture.Tests;

/// <summary>API-02 (GET and POST only), API-03 (route prefix) and API-08 (authorization metadata) for every endpoint.</summary>
public sealed class EndpointTests : IAsyncLifetime
{
    private const string Prefix = "/api/buildinghub/v1/";

    private readonly HostFactory _factory = new();
    private List<RouteEndpoint> _endpoints = [];

    public ValueTask InitializeAsync()
    {
        _endpoints = [.. _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()];
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public void There_are_api_endpoints_to_check() =>
        Assert.Contains(_endpoints, e => Route(e).StartsWith(Prefix, StringComparison.Ordinal));

    [Fact]
    public void Api_routes_use_the_prefix()
    {
        var wrong = _endpoints.Select(Route)
            .Where(r => r.StartsWith("/api", StringComparison.OrdinalIgnoreCase) && !r.StartsWith(Prefix, StringComparison.Ordinal));
        Assert.Empty(wrong);
    }

    [Fact]
    public void Api_endpoints_use_only_get_and_post()
    {
        var wrong = ApiEndpoints()
            .Where(e => e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods is not { Count: > 0 } methods
                || methods.Any(m => m is not ("GET" or "POST")))
            .Select(Route);
        Assert.Empty(wrong);
    }

    [Fact]
    public void Api_endpoints_declare_authorization()
    {
        var wrong = ApiEndpoints()
            .Where(e => e.Metadata.GetMetadata<IAuthorizeData>() is null && e.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .Select(Route);
        Assert.Empty(wrong);
    }

    private IEnumerable<RouteEndpoint> ApiEndpoints() =>
        _endpoints.Where(e => Route(e).StartsWith(Prefix, StringComparison.Ordinal));

    private static string Route(RouteEndpoint endpoint) => "/" + endpoint.RoutePattern.RawText?.TrimStart('/');

    private sealed class HostFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:BuildingHub", "Host=127.0.0.1;Port=1;Database=None");
            builder.UseSetting("Ledger:Seal:Keys", "test-only-key-for-sealing-the-ledger");
            builder.UseSetting("Messaging:OutboxIntervalSeconds", "0");
            builder.UseSetting("Jobs:Mode", "Manual");
            builder.UseSetting("Jobs:CatchUpSeconds", "0");
        }
    }
}
