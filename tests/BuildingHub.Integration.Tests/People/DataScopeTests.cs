using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.People;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static BuildingHub.Integration.Tests.People.PeopleData;

namespace BuildingHub.Integration.Tests.People;

/// <summary>
/// What past managers, owners and residents read (R-0004 FR-4, FR-5). The ledger and statements arrive in M2 and M5;
/// until then the scopes are checked on people, tenures and occupancy, which use the same rules. Synthetic data only.
/// </summary>
public sealed class DataScopeTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string ResidentPassword = "resident-pass-2207-r";

    // 1403/06/31, the last day of the past manager's term, and the next day.
    private static readonly DateOnly TermEnd = new(2024, 9, 21);
    private static readonly DateOnly AfterTerm = new(2024, 9, 22);

    private AppHost _host = null!;
    private ApiClient _manager = null!;
    private long _apartment5;
    private long _apartment8;
    private long _resident;
    private long _neighbour;
    private long _earlyTenant;
    private long _lateTenant;
    private long _earlyTenure;
    private long _lateTenure;
    private long _neighbourTenure;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        await SetupData.RunAsync(_host);
        _apartment5 = await ApartmentAsync(_host, "5");
        _apartment8 = await ApartmentAsync(_host, "8");
        _manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);

        // The resident of AC-3: apartment 5 until 1403/12/29, apartment 8 from 1404/01/01.
        _resident = await PersonAsync(_manager, "Sample Resident", "0912 000 0501");
        _neighbour = await PersonAsync(_manager, "Sample Neighbour", "0912 000 0502");
        await _manager.PostOkAsync<CreateTenureResponse>("buildings/sample-tower/people/tenures", Residency(_apartment5, Farvardin1403, LastOf1403, _resident));
        _neighbourTenure = (await _manager.PostOkAsync<CreateTenureResponse>("buildings/sample-tower/people/tenures", Residency(_apartment5, Farvardin1404, null, _neighbour))).Tenures[0].Id;
        await _manager.PostOkAsync<CreateTenureResponse>("buildings/sample-tower/people/tenures", Residency(_apartment8, Farvardin1404, null, _resident));
        await _manager.PostOkAsync<HeadcountItem>("buildings/sample-tower/people/headcounts", new CreateHeadcountRequest(_apartment5, Farvardin1403, null, 2));

        // The past manager of AC-2 sees apartment 8's tenants around the end of the term.
        _earlyTenant = await PersonAsync(_manager, "Sample Early Tenant", "0912 000 0503");
        _lateTenant = await PersonAsync(_manager, "Sample Late Tenant", "0912 000 0504");
        _earlyTenure = (await _manager.PostOkAsync<CreateTenureResponse>("buildings/sample-tower/people/tenures", Residency(_apartment8, Farvardin1403, TermEnd.AddDays(-10), _earlyTenant))).Tenures[0].Id;
        _lateTenure = (await _manager.PostOkAsync<CreateTenureResponse>("buildings/sample-tower/people/tenures", Residency(_apartment8, AfterTerm, LastOf1403, _lateTenant))).Tenures[0].Id;
        await _manager.PostOkAsync<HeadcountItem>("buildings/sample-tower/people/headcounts", new CreateHeadcountRequest(_apartment8, Farvardin1403, null, 3));

        var pastManager = await StaffAccounts.CreateAsync(_host, "pastmanager", null);
        await _host.WithDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Access"."ManagementTerm" ("TenantId", "UserId", "StartedAt", "EndedAt", "CreatedAt")
            VALUES ((SELECT "Id" FROM "Tenancy"."Tenant"), {pastManager}, {new DateTimeOffset(2023, 3, 21, 8, 0, 0, TimeSpan.Zero)}, {new DateTimeOffset(2024, 9, 21, 12, 0, 0, TimeSpan.Zero)}, {DateTimeOffset.UtcNow})
            """));

        // The term made the account a member, and the membership outlives the term (ADR 0021).
        await _host.WithDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Tenancy"."Membership" ("TenantId", "UserId", "Status", "CreatedAt")
            VALUES ((SELECT "Id" FROM "Tenancy"."Tenant"), {pastManager}, 'Active', {DateTimeOffset.UtcNow})
            """));
    }

    public async ValueTask DisposeAsync()
    {
        _manager.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    [Trait("AC", "R-0004.AC-2")]
    public async Task A_past_manager_reads_only_their_term_without_contact_details()
    {
        using var past = await StaffAccounts.SignInAsync(_host, "pastmanager", StaffAccounts.Password);
        Assert.Contains(Role.PastManager, (await past.GetOkAsync<BuildingSessionResponse>("buildings/sample-tower/access/session")).Roles);

        var tenures = await past.GetOkAsync<PagedList<TenureSummary>>($"buildings/sample-tower/people/tenures?apartmentId={_apartment8}");
        Assert.Equal([_earlyTenure], tenures.Items.Select(t => t.Id));
        await ApiClient.AssertProblemAsync(await past.GetAsync($"buildings/sample-tower/people/tenures/{_lateTenure}"), HttpStatusCode.NotFound, "http.not_found");

        var people = await past.GetOkAsync<PagedList<PartySummary>>("buildings/sample-tower/people/parties?pageSize=200");
        var early = Assert.Single(people.Items, p => p.Id == _earlyTenant);
        Assert.Equal(("Sample Early Tenant", (string?)null, (string?)null), (early.DisplayName, early.Mobile, early.Email));
        Assert.DoesNotContain(people.Items, p => p.Id == _lateTenant);
        Assert.All(people.Items, p => Assert.Null(p.Mobile));
        await ApiClient.AssertProblemAsync(await past.GetAsync($"buildings/sample-tower/people/parties/{_lateTenant}"), HttpStatusCode.NotFound, "http.not_found");
        Assert.Empty((await past.GetOkAsync<PagedList<PartySummary>>("buildings/sample-tower/people/parties?search=%2B989120000503")).Items);

        var headcount = Assert.Single(await past.GetOkAsync<List<HeadcountItem>>($"buildings/sample-tower/people/headcounts?apartmentId={_apartment8}"));
        Assert.Equal((Farvardin1403, (DateOnly?)TermEnd, 3), (headcount.FromDate, headcount.ToDate, headcount.Count));
        var occupancy = await past.GetOkAsync<OccupancyResponse>($"buildings/sample-tower/people/occupancy?apartmentId={_apartment8}&from=2024-09-01&to=2024-10-31");
        Assert.Equal(TermEnd, occupancy.Segments[^1].ToDate);
        Assert.All(occupancy.Segments, s => Assert.True(s.ToDate <= TermEnd));
        await ApiClient.AssertProblemAsync(
            await past.GetAsync($"buildings/sample-tower/people/occupancy?apartmentId={_apartment8}&from={AfterTerm:yyyy-MM-dd}&to=2024-10-31"),
            HttpStatusCode.NotFound,
            "http.not_found");
    }

    [Fact]
    [Trait("AC", "R-0004.AC-3")]
    public async Task A_resident_who_moved_sees_each_apartment_for_the_days_they_lived_there()
    {
        await AccountForAsync(_host, _resident, "09120000501", ResidentPassword);
        using var resident = _host.CreateClient();

        Assert.Equal(LoginOutcome.SignedIn, await resident.LoginAsync("09120000501", ResidentPassword));
        Assert.Contains(Role.Resident, (await resident.GetOkAsync<BuildingSessionResponse>("buildings/sample-tower/access/session")).Roles);

        var tenures = (await resident.GetOkAsync<PagedList<TenureSummary>>("buildings/sample-tower/people/tenures?sort=fromDate&dir=asc")).Items;
        Assert.Equal(
            [(_apartment5, Farvardin1403, (DateOnly?)LastOf1403), (_apartment8, Farvardin1404, null)],
            tenures.Select(t => (t.ApartmentId, t.FromDate, t.ToDate)));
        await ApiClient.AssertProblemAsync(await resident.GetAsync($"buildings/sample-tower/people/tenures/{_neighbourTenure}"), HttpStatusCode.NotFound, "http.not_found");

        var apartment5 = await resident.GetOkAsync<OccupancyResponse>($"buildings/sample-tower/people/occupancy?apartmentId={_apartment5}&from=2025-03-01&to=2025-04-30");
        Assert.Equal(LastOf1403, apartment5.Segments[^1].ToDate);
        var apartment8 = await resident.GetOkAsync<OccupancyResponse>($"buildings/sample-tower/people/occupancy?apartmentId={_apartment8}&from=2025-03-01&to=2025-04-30");
        Assert.Equal(Farvardin1404, apartment8.Segments[0].FromDate);
        var headcount = Assert.Single(await resident.GetOkAsync<List<HeadcountItem>>($"buildings/sample-tower/people/headcounts?apartmentId={_apartment5}"));
        Assert.Equal((Farvardin1403, (DateOnly?)LastOf1403), (headcount.FromDate, headcount.ToDate));

        var own = await resident.GetOkAsync<PartySummary>($"buildings/sample-tower/people/parties/{_resident}");
        Assert.Equal("+989120000501", own.Mobile);
        Assert.True(own.IsMine);
        await ApiClient.AssertProblemAsync(await resident.GetAsync($"buildings/sample-tower/people/parties/{_neighbour}"), HttpStatusCode.NotFound, "http.not_found");
    }

    [Fact]
    public async Task Residents_and_past_managers_never_write()
    {
        using var past = await StaffAccounts.SignInAsync(_host, "pastmanager", StaffAccounts.Password);

        using var refused = await past.PostAsync("buildings/sample-tower/people/parties", Real("Sample Intruder"));

        await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Forbidden, "access.forbidden_role");
    }
}
