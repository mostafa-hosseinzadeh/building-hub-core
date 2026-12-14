using System.Net;
using BuildingHub.Contracts.People;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using static BuildingHub.Integration.Tests.People.PeopleData;

namespace BuildingHub.Integration.Tests.People;

/// <summary>Headcounts, vacancy periods and the occupancy timeline (R-0002 FR-5, FR-6, FR-8).</summary>
public sealed class OccupancyTests(DatabaseFixture database) : IAsyncLifetime
{
    private AppHost _host = null!;
    private ApiClient _manager = null!;
    private long _apartment;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        await SetupData.RunAsync(_host);
        _apartment = await ApartmentAsync(_host, "5");
        _manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
    }

    public async ValueTask DisposeAsync()
    {
        _manager.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    [Trait("AC", "R-0002.AC-5")]
    public async Task A_headcount_of_zero_is_accepted_and_shown_in_the_occupancy()
    {
        await _manager.PostOkAsync<CreateTenureResponse>("buildings/sample-tower/people/tenures", Residency(_apartment, Farvardin1403));
        var zero = await _manager.PostOkAsync<HeadcountItem>("buildings/sample-tower/people/headcounts", new CreateHeadcountRequest(_apartment, Farvardin1403, LastOf1403, 0));

        var occupancy = await _manager.GetOkAsync<OccupancyResponse>(
            $"buildings/sample-tower/people/occupancy?apartmentId={_apartment}&from={Farvardin1403:yyyy-MM-dd}&to={Farvardin1404:yyyy-MM-dd}");

        Assert.Equal(0, zero.Count);
        Assert.Equal(
            [new OccupancySegment(Farvardin1403, LastOf1403, false, 0), new OccupancySegment(LastOf1403.AddDays(1), Farvardin1404, false, null)],
            occupancy.Segments);
    }

    [Fact]
    public async Task Overlapping_headcounts_are_refused_and_corrections_are_audited()
    {
        var first = await _manager.PostOkAsync<HeadcountItem>("buildings/sample-tower/people/headcounts", new CreateHeadcountRequest(_apartment, Farvardin1403, null, 3));

        using var overlap = await _manager.PostAsync("buildings/sample-tower/people/headcounts", new CreateHeadcountRequest(_apartment, Farvardin1404, null, 2));
        await ApiClient.AssertProblemAsync(overlap, HttpStatusCode.Conflict, "people.headcount_overlap");

        await _manager.PostOkAsync<HeadcountItem>($"buildings/sample-tower/people/headcounts/{first.Id}/update", new UpdateHeadcountRequest(Farvardin1403, LastOf1403, 3));
        await _manager.PostOkAsync<HeadcountItem>("buildings/sample-tower/people/headcounts", new CreateHeadcountRequest(_apartment, Farvardin1404, null, 2));
        await _manager.PostOkAsync<HeadcountItem>($"buildings/sample-tower/people/headcounts/{first.Id}/delete", null);

        var left = await _manager.GetOkAsync<List<HeadcountItem>>($"buildings/sample-tower/people/headcounts?apartmentId={_apartment}");
        Assert.Equal(2, Assert.Single(left).Count);
        var actions = await _host.WithDbAsync(db => Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
            db.AuditEvents.Where(e => e.EntityType == "Headcount").OrderBy(e => e.Id).Select(e => e.Action)));
        Assert.Equal(["people.headcount_created", "people.headcount_updated", "people.headcount_created", "people.headcount_deleted"], actions);
    }

    [Fact]
    public async Task A_vacancy_period_makes_a_lived_in_apartment_vacant()
    {
        await _manager.PostOkAsync<CreateTenureResponse>("buildings/sample-tower/people/tenures", Residency(_apartment, Farvardin1403));
        var vacancy = await _manager.PostOkAsync<VacancyItem>("buildings/sample-tower/people/vacancies", new CreateVacancyRequest(_apartment, Farvardin1404, Farvardin1404.AddDays(9), "renovation"));

        using var overlap = await _manager.PostAsync("buildings/sample-tower/people/vacancies", new CreateVacancyRequest(_apartment, Farvardin1404.AddDays(9), null, null));
        await ApiClient.AssertProblemAsync(overlap, HttpStatusCode.Conflict, "people.vacancy_overlap");

        var occupancy = await _manager.GetOkAsync<OccupancyResponse>(
            $"buildings/sample-tower/people/occupancy?apartmentId={_apartment}&from={Farvardin1404:yyyy-MM-dd}&to={Farvardin1404.AddDays(19):yyyy-MM-dd}");
        Assert.Equal([true, false], occupancy.Segments.Select(s => s.IsVacant));
        Assert.Equal(Farvardin1404.AddDays(9), occupancy.Segments[0].ToDate);

        await _manager.PostOkAsync<VacancyItem>($"buildings/sample-tower/people/vacancies/{vacancy.Id}/delete", null);
        Assert.Empty(await _manager.GetOkAsync<List<VacancyItem>>($"buildings/sample-tower/people/vacancies?apartmentId={_apartment}"));
    }

    [Fact]
    public async Task The_occupancy_range_is_checked()
    {
        using var reversed = await _manager.GetAsync($"buildings/sample-tower/people/occupancy?apartmentId={_apartment}&from=2025-03-21&to=2025-03-20");
        await ApiClient.AssertProblemAsync(reversed, HttpStatusCode.BadRequest, "validation.invalid_request");
        using var unknown = await _manager.GetAsync("buildings/sample-tower/people/occupancy?apartmentId=999999&from=2025-03-21&to=2025-03-22");
        await ApiClient.AssertProblemAsync(unknown, HttpStatusCode.NotFound, "http.not_found");
    }
}
