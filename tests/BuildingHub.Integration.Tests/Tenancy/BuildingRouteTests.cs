using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Integration.Tests.Tenancy;

/// <summary>Building routes (R-0023 FR-3, FR-4): set once by the manager, changed by the administrator, old routes
/// redirecting until the administrator removes the redirect. Runs on both engines. Synthetic data only.</summary>
public sealed class BuildingRouteTests(DatabaseFixture database) : IAsyncLifetime
{
    private AppHost _host = null!;
    private SampleSetup _setup = null!;
    private ApiClient _admin = null!;
    private ApiClient _manager = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        _setup = await SetupData.RunAsync(_host);
        _admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        _manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword, followRedirects: false);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _manager.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task The_manager_sets_the_route_of_a_building_that_has_none()
    {
        var buildingId = await SetupData.CreateBuildingAsync(_host, _setup.ManagerUserId, SetupData.Building(route: null, name: "New Tower"));
        var listed = (await _manager.GetSessionAsync()).Buildings.Single(b => b.Id == buildingId);
        Assert.Null(listed.Route);

        var set = await _manager.PostOkAsync<RouteResponse>($"access/buildings/{buildingId}/route", new RouteRequest("New-Tower"));

        Assert.Equal("new-tower", set.Route);
        Assert.Equal("new-tower", (await _manager.GetSessionAsync()).Buildings.Single(b => b.Id == buildingId).Route);
        Assert.Equal("New Tower", (await _manager.GetOkAsync<BuildingSessionResponse>("buildings/new-tower/access/session")).Name);
    }

    [Fact]
    [Trait("AC", "R-0023.AC-2")]
    public async Task The_manager_cannot_set_the_route_again()
    {
        using var response = await _manager.PostAsync($"access/buildings/{_setup.BuildingId}/route", new RouteRequest("another-tower"));

        await ApiClient.AssertProblemAsync(response, HttpStatusCode.Conflict, "tenancy.route_fixed");
    }

    [Fact]
    public async Task Only_the_buildings_manager_sets_its_route_and_routes_follow_the_rules()
    {
        var buildingId = await SetupData.CreateBuildingAsync(_host, _setup.ManagerUserId, SetupData.Building(route: null, name: "New Tower"));
        await StaffAccounts.CreateAsync(_host, "outsider", null);
        using var stranger = await StaffAccounts.SignInAsync(_host, "outsider", StaffAccounts.Password);

        using var notMine = await stranger.PostAsync($"access/buildings/{buildingId}/route", new RouteRequest("new-tower"));
        await ApiClient.AssertProblemAsync(notMine, HttpStatusCode.NotFound, "tenancy.building_not_found");

        foreach (var (route, code) in new[] { ("admin", "tenancy.route_reserved"), ("9tower", "tenancy.route_invalid"), (SetupData.Route, "tenancy.route_taken") })
        {
            using var response = await _manager.PostAsync($"access/buildings/{buildingId}/route", new RouteRequest(route));
            var problem = await ApiClient.AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation.invalid_request");
            Assert.Contains(code, problem.GetRawText(), StringComparison.Ordinal);
        }
    }

    [Fact]
    [Trait("AC", "R-0023.AC-3")]
    public async Task An_old_route_redirects_pages_and_api_calls_to_the_new_one()
    {
        await _admin.PostOkAsync<RouteResponse>($"platform/buildings/{_setup.BuildingId}/route", new RouteRequest("sample-tower-2"));

        using var page = await _manager.Http.GetAsync(new Uri("/sample-tower/apartments?asOf=2026-04-01", UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.MovedPermanently, page.StatusCode);
        Assert.Equal("/sample-tower-2/apartments?asOf=2026-04-01", page.Headers.Location!.OriginalString);

        using var read = await _manager.GetAsync("buildings/sample-tower/apartments?page=1");
        Assert.Equal(HttpStatusCode.PermanentRedirect, read.StatusCode);
        Assert.Equal("/api/buildinghub/v1/buildings/sample-tower-2/apartments?page=1", read.Headers.Location!.OriginalString);

        using var write = await _manager.PostAsync("buildings/sample-tower/apartments", new CreateApartmentRequest("7", 1, null, 80m, 1, 0, 1m, new DateOnly(2026, 3, 21)));
        Assert.Equal(HttpStatusCode.PermanentRedirect, write.StatusCode);
        Assert.Equal("/api/buildinghub/v1/buildings/sample-tower-2/apartments", write.Headers.Location!.OriginalString);

        Assert.Equal(0, (await _manager.GetOkAsync<PagedList<ApartmentSummary>>("buildings/sample-tower-2/apartments")).Total);
        var audit = await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().Where(e => e.Action == "tenancy.route_changed").Select(e => e.TenantId).ToListAsync());
        Assert.Equal([_setup.BuildingId], audit);
    }

    [Fact]
    public async Task An_old_route_is_not_given_to_another_building_until_its_redirect_is_removed()
    {
        await _admin.PostOkAsync<RouteResponse>($"platform/buildings/{_setup.BuildingId}/route", new RouteRequest("sample-tower-2"));
        var other = await SetupData.CreateBuildingAsync(_host, _setup.ManagerUserId, SetupData.Building(route: null, name: "Other Tower"));

        using var taken = await _manager.PostAsync($"access/buildings/{other}/route", new RouteRequest(SetupData.Route));
        Assert.Contains("tenancy.route_taken", await taken.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);

        using var current = await _admin.PostAsync($"platform/buildings/{_setup.BuildingId}/redirects/remove", new RouteRequest("sample-tower-2"));
        await ApiClient.AssertProblemAsync(current, HttpStatusCode.NotFound, "tenancy.redirect_not_found");
        await _admin.PostOkAsync<RouteResponse>($"platform/buildings/{_setup.BuildingId}/redirects/remove", new RouteRequest(SetupData.Route));

        using var gone = await _manager.GetAsync("buildings/sample-tower/apartments");
        await ApiClient.AssertProblemAsync(gone, HttpStatusCode.NotFound, "tenancy.building_not_found");
        Assert.Equal(SetupData.Route, (await _manager.PostOkAsync<RouteResponse>($"access/buildings/{other}/route", new RouteRequest(SetupData.Route))).Route);

        var details = await _admin.GetOkAsync<PlatformBuildingDetails>($"platform/buildings/{_setup.BuildingId}");
        Assert.Equal(["sample-tower-2", SetupData.Route], details.Routes.Select(r => r.Route));
        Assert.True(details.Routes[0].Current);
        Assert.NotNull(details.Routes[1].RedirectRemovedAt);
    }

    [Fact]
    public async Task Going_back_to_a_redirecting_route_takes_it_up_again()
    {
        await _admin.PostOkAsync<RouteResponse>($"platform/buildings/{_setup.BuildingId}/route", new RouteRequest("sample-tower-2"));

        await _admin.PostOkAsync<RouteResponse>($"platform/buildings/{_setup.BuildingId}/route", new RouteRequest(SetupData.Route));

        Assert.Equal(SetupData.Route, (await _manager.GetOkAsync<BuildingSessionResponse>($"buildings/{SetupData.Route}/access/session")).Route);
        using var old = await _manager.GetAsync("buildings/sample-tower-2/access/session");
        Assert.Equal(HttpStatusCode.PermanentRedirect, old.StatusCode);
        Assert.Equal(2, await _host.WithDbAsync(db => db.TenantRoutes.CountAsync()));
    }

    [Fact]
    public async Task Only_the_administrator_changes_a_route()
    {
        using var response = await _manager.PostAsync($"platform/buildings/{_setup.BuildingId}/route", new RouteRequest("sample-tower-2"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
