using System.Globalization;
using System.Net;
using BuildingHub.Api.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.People;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BuildingHub.Integration.Tests.People.PeopleData;

namespace BuildingHub.Integration.Tests.Tenancy;

/// <summary>
/// Two buildings in one installation see nothing of each other (ADR 0020; R-0023 AC-4): every endpoint of one building
/// answers "not found" to the other's manager, rows of one building are not found under the other's route, and no
/// row of one refers to a row of the other. Runs on both engines. Synthetic data only.
/// </summary>
public sealed class TenantIsolationTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string OtherRoute = "other-tower";
    private const string OtherManagerPassword = StaffAccounts.Password;

    private AppHost _host = null!;
    private ApiClient _manager = null!;
    private ApiClient _otherManager = null!;
    private Dictionary<string, long> _ids = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        await SetupData.RunAsync(_host);
        await CreateOtherBuildingAsync();
        _manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
        _otherManager = await StaffAccounts.SignInAsync(_host, "othermanager", OtherManagerPassword);

        var apartment = await ApartmentAsync(_host, "1");
        var person = await PersonAsync(_manager, "Sample Resident", "0912 000 0601");
        var tenure = (await _manager.PostOkAsync<CreateTenureResponse>("buildings/sample-tower/people/tenures", Residency(apartment, Farvardin1404, null, person))).Tenures[0].Id;
        var headcount = (await _manager.PostOkAsync<HeadcountItem>("buildings/sample-tower/people/headcounts", new CreateHeadcountRequest(apartment, Farvardin1404, null, 2))).Id;
        var vacancy = (await _manager.PostOkAsync<VacancyItem>("buildings/sample-tower/people/vacancies", new CreateVacancyRequest(apartment, Farvardin1403, LastOf1403, null))).Id;
        _ids = new() { ["apartment"] = apartment, ["person"] = person, ["tenure"] = tenure, ["headcount"] = headcount, ["vacancy"] = vacancy };
    }

    public async ValueTask DisposeAsync()
    {
        _manager.Dispose();
        _otherManager.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    [Trait("AC", "R-0023.AC-4")]
    public async Task Every_endpoint_of_a_building_is_not_found_for_the_manager_of_another()
    {
        var endpoints = BuildingEndpoints();
        Assert.True(endpoints.Count >= 25, $"only {endpoints.Count} building endpoints found");

        var leaks = new List<string>();
        foreach (var (method, pattern) in endpoints)
        {
            var path = Fill(pattern, SetupData.Route);
            using var response = method == "GET" ? await _otherManager.GetAsync(path) : await _otherManager.PostAsync(path, new { });
            var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            if (response.StatusCode != HttpStatusCode.NotFound || !body.Contains("tenancy.building_not_found", StringComparison.Ordinal))
            {
                leaks.Add($"{method} {path}: {(int)response.StatusCode} {body}");
            }
        }

        Assert.Empty(leaks);
    }

    [Fact]
    [Trait("AC", "R-0023.AC-4")]
    public async Task Rows_of_a_building_are_not_found_under_the_route_of_another()
    {
        foreach (var path in new[]
        {
            $"apartments/{_ids["apartment"]}",
            $"people/persons/{_ids["person"]}",
            $"people/tenures/{_ids["tenure"]}",
        })
        {
            await ApiClient.AssertProblemAsync(await _otherManager.GetAsync($"buildings/{OtherRoute}/{path}"), HttpStatusCode.NotFound, "http.not_found");
        }

        using var update = await _otherManager.PostAsync(
            $"buildings/{OtherRoute}/apartments/{_ids["apartment"]}/update", new UpdateApartmentRequest("1", 1, "moved"));
        await ApiClient.AssertProblemAsync(update, HttpStatusCode.NotFound, "http.not_found");
        Assert.Equal(0, (await _otherManager.GetOkAsync<PagedList<ApartmentSummary>>($"buildings/{OtherRoute}/apartments")).Total);
        Assert.Equal(0, (await _otherManager.GetOkAsync<PagedList<PersonSummary>>($"buildings/{OtherRoute}/people/persons")).Total);
        Assert.Equal(0, (await _otherManager.GetOkAsync<PagedList<TenureSummary>>($"buildings/{OtherRoute}/people/tenures")).Total);
    }

    [Fact]
    [Trait("AC", "R-0023.AC-12")]
    [Trait("AC", "R-0004.AC-1")]
    public async Task The_administrator_reads_every_building_and_changes_nothing_in_it()
    {
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        var endpoints = BuildingEndpoints();

        var wrong = new List<string>();
        foreach (var (method, pattern) in endpoints)
        {
            var path = Fill(pattern, SetupData.Route);
            using var response = method == "GET" ? await admin.GetAsync(path) : await admin.PostAsync(path, new { });
            var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            var refusedAsReadOnly = response.StatusCode == HttpStatusCode.Forbidden && body.Contains("tenancy.building_read_only", StringComparison.Ordinal);
            // A read the auditor may not make either (the manager's own lists) is refused by role, not by building.
            if (method == "GET" ? body.Contains("tenancy.", StringComparison.Ordinal) : !refusedAsReadOnly)
            {
                wrong.Add($"{method} {path}: {(int)response.StatusCode} {body}");
            }
        }

        Assert.Empty(wrong);
        Assert.Equal(1, (await admin.GetOkAsync<PagedList<ApartmentSummary>>($"buildings/{SetupData.Route}/apartments")).Total);
        Assert.Equal(1, (await admin.GetOkAsync<PagedList<PersonSummary>>($"buildings/{SetupData.Route}/people/persons")).Total);
        var session = await admin.GetOkAsync<BuildingHub.Contracts.Access.BuildingSessionResponse>($"buildings/{OtherRoute}/access/session");
        Assert.True(session.ReadOnly);
        Assert.Empty(session.Roles);
    }

    [Fact]
    public async Task A_building_cannot_refer_to_the_rows_of_another()
    {
        using var tenure = await _otherManager.PostAsync($"buildings/{OtherRoute}/people/tenures", Residency(_ids["apartment"], Farvardin1404, null, _ids["person"]));
        var problem = await ApiClient.AssertProblemAsync(tenure, HttpStatusCode.BadRequest, "validation.invalid_request");
        Assert.Contains("apartmentId", problem.GetRawText(), StringComparison.Ordinal);

        using var headcount = await _otherManager.PostAsync($"buildings/{OtherRoute}/people/headcounts", new CreateHeadcountRequest(_ids["apartment"], Farvardin1404, null, 1));
        Assert.NotEqual(HttpStatusCode.OK, headcount.StatusCode);
        Assert.Equal(1, await _host.WithDbAsync(db => db.Headcounts.CountAsync()));
    }

    [Fact]
    public async Task The_session_lists_each_users_own_buildings_and_each_building_keeps_its_own_audit_chain()
    {
        Assert.Equal([SetupData.Route], (await _manager.GetSessionAsync()).Buildings.Select(b => b.Route));
        Assert.Equal([OtherRoute], (await _otherManager.GetSessionAsync()).Buildings.Select(b => b.Route));

        await _otherManager.PostOkAsync<PersonSummary>($"buildings/{OtherRoute}/people/persons", new SavePersonRequest("Sample Neighbour", null, null));

        var chains = await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.Action == "people.person_created").Select(e => e.TenantId).ToListAsync());
        Assert.Equal(2, chains.Distinct().Count());
        Assert.DoesNotContain(null, chains);
    }

    /// <summary>The second building, with its own manager.</summary>
    private async Task CreateOtherBuildingAsync()
    {
        var managerId = await StaffAccounts.CreateAsync(_host, "othermanager", null);
        await SetupData.CreateBuildingAsync(_host, managerId, SetupData.Building(OtherRoute, "Other Tower"));
    }

    /// <summary>Every endpoint under <c>/buildings/{route}</c>, as method and route pattern.</summary>
    private List<(string Method, string Pattern)> BuildingEndpoints() =>
        [.. _host.Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<BuildingScopeMetadata>() is not null)
            .SelectMany(e => (e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods ?? ["GET"])
                .Select(m => (m, e.RoutePattern.RawText!)))];

    /// <summary>The path of a pattern, under the API prefix, with the route and any id of the sample building.</summary>
    private string Fill(string pattern, string route)
    {
        var path = pattern[(pattern.IndexOf("buildings/", StringComparison.Ordinal))..];
        path = System.Text.RegularExpressions.Regex.Replace(path, "{route[^}]*}", route);
        return System.Text.RegularExpressions.Regex.Replace(path, "{[^}]+}", _ids["apartment"].ToString(CultureInfo.InvariantCulture)).TrimEnd('/');
    }
}
