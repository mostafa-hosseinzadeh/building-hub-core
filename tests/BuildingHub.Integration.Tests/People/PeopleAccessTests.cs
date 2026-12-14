using System.Globalization;
using System.Net;
using BuildingHub.Contracts.People;
using BuildingHub.Domain.Access;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using static BuildingHub.Integration.Tests.People.PeopleData;

namespace BuildingHub.Integration.Tests.People;

/// <summary>Who may read and change people, tenures and occupancy, per role (R-0004 FR-3, FR-6, NFR-1). What past
/// managers, owners and residents read is in <see cref="DataScopeTests"/>.</summary>
public sealed class PeopleAccessTests(DatabaseFixture database) : IAsyncLifetime
{
    private AppHost _host = null!;
    private long _apartmentId;
    private long _personId;
    private long _tenureId;
    private long _headcountId;
    private long _vacancyId;

    public static TheoryData<string> Writes => new()
    {
        "buildings/sample-tower/people/persons",
        "buildings/sample-tower/people/persons/{person}/update",
        "buildings/sample-tower/people/tenures",
        "buildings/sample-tower/people/tenures/{tenure}/update",
        "buildings/sample-tower/people/tenures/{tenure}/end",
        "buildings/sample-tower/people/headcounts",
        "buildings/sample-tower/people/headcounts/{headcount}/update",
        "buildings/sample-tower/people/headcounts/{headcount}/delete",
        "buildings/sample-tower/people/vacancies",
        "buildings/sample-tower/people/vacancies/{vacancy}/update",
        "buildings/sample-tower/people/vacancies/{vacancy}/delete",
    };

    public static TheoryData<string> Reads => new()
    {
        "buildings/sample-tower/people/persons",
        "buildings/sample-tower/people/persons/{person}",
        "buildings/sample-tower/people/tenures",
        "buildings/sample-tower/people/tenures/{tenure}",
        "buildings/sample-tower/people/headcounts?apartmentId={apartment}",
        "buildings/sample-tower/people/vacancies?apartmentId={apartment}",
        "buildings/sample-tower/people/occupancy?apartmentId={apartment}&from=2025-03-21&to=2025-04-20",
    };

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        await SetupData.RunAsync(_host);
        await StaffAccounts.CreateAsync(_host, "auditor", Role.Auditor);
        await StaffAccounts.CreateAsync(_host, "plainuser", null);
        _apartmentId = await ApartmentAsync(_host, "1");
        using var manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
        _personId = await PersonAsync(manager, "Sample Person");
        _tenureId = (await manager.PostOkAsync<CreateTenureResponse>("buildings/sample-tower/people/tenures", Residency(_apartmentId, Farvardin1403, null, _personId))).Tenures[0].Id;
        _headcountId = (await manager.PostOkAsync<HeadcountItem>("buildings/sample-tower/people/headcounts", new CreateHeadcountRequest(_apartmentId, Farvardin1403, LastOf1403, 2))).Id;
        _vacancyId = (await manager.PostOkAsync<VacancyItem>("buildings/sample-tower/people/vacancies", new CreateVacancyRequest(_apartmentId, Farvardin1403, Farvardin1403, null))).Id;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Theory]
    [MemberData(nameof(Writes))]
    public async Task Only_the_manager_changes_people_and_occupancy(string path)
    {
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        using var auditor = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);
        using var plain = await StaffAccounts.SignInAsync(_host, "plainuser", StaffAccounts.Password);
        using var anonymous = _host.CreateClient();
        using var manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);

        using var refused = await auditor.PostAsync(Path(path), Body(path));
        await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Forbidden, "access.forbidden_role");

        // Users without a role here do not see the building; the administrator reads it but changes nothing (ADR 0020
        // revised, R-0004 AC-1).
        using var hidden = await plain.PostAsync(Path(path), Body(path));
        await ApiClient.AssertProblemAsync(hidden, HttpStatusCode.NotFound, "tenancy.building_not_found");
        using var readOnly = await admin.PostAsync(Path(path), Body(path));
        await ApiClient.AssertProblemAsync(readOnly, HttpStatusCode.Forbidden, "tenancy.building_read_only");

        using var unauthenticated = await anonymous.PostAsync(Path(path), Body(path));
        await ApiClient.AssertProblemAsync(unauthenticated, HttpStatusCode.Unauthorized, "access.unauthenticated");
        using var allowed = await manager.PostAsync(Path(path), Body(path));
        Assert.True(allowed.IsSuccessStatusCode, $"{path}: {(int)allowed.StatusCode} {await allowed.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
    }

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task The_manager_the_auditor_and_the_administrator_read_people_and_occupancy(string path)
    {
        foreach (var (login, password, allowed) in new[]
        {
            ("manager", SetupData.ManagerPassword, true),
            ("auditor", StaffAccounts.Password, true),
            ("admin", SetupData.AdminPassword, true),
            ("plainuser", StaffAccounts.Password, false),
        })
        {
            using var client = await StaffAccounts.SignInAsync(_host, login, password);
            using var response = await client.GetAsync(Path(path));
            if (allowed)
            {
                Assert.True(HttpStatusCode.OK == response.StatusCode, $"{login} {path}: {(int)response.StatusCode}");
            }
            else
            {
                await ApiClient.AssertProblemAsync(response, HttpStatusCode.NotFound, "tenancy.building_not_found");
            }
        }

        using var anonymous = _host.CreateClient();
        await ApiClient.AssertProblemAsync(await anonymous.GetAsync(Path(path)), HttpStatusCode.Unauthorized, "access.unauthenticated");
    }

    private string Path(string path) => path
        .Replace("{apartment}", Id(_apartmentId), StringComparison.Ordinal)
        .Replace("{person}", Id(_personId), StringComparison.Ordinal)
        .Replace("{tenure}", Id(_tenureId), StringComparison.Ordinal)
        .Replace("{headcount}", Id(_headcountId), StringComparison.Ordinal)
        .Replace("{vacancy}", Id(_vacancyId), StringComparison.Ordinal);

    private static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);

    /// <summary>A valid body for each write. Each runs once per test host, so creates use dates nothing else uses.</summary>
    private object? Body(string path) => path switch
    {
        "buildings/sample-tower/people/persons" or "buildings/sample-tower/people/persons/{person}/update" => new SavePersonRequest("Sample Person", null, null),
        "buildings/sample-tower/people/tenures" => Residency(_apartmentId, Farvardin1404.AddYears(5)) with { Kind = TenureKind.Ownership, CoOwners = [new(_personId, 100m)] },
        "buildings/sample-tower/people/tenures/{tenure}/update" => new UpdateTenureRequest(Farvardin1403, null, _personId, null),
        "buildings/sample-tower/people/tenures/{tenure}/end" => new EndTenureRequest(Farvardin1404.AddYears(1)),
        "buildings/sample-tower/people/headcounts" => new CreateHeadcountRequest(_apartmentId, Farvardin1404.AddYears(20), null, 1),
        "buildings/sample-tower/people/headcounts/{headcount}/update" => new UpdateHeadcountRequest(Farvardin1403, LastOf1403, 2),
        "buildings/sample-tower/people/vacancies" => new CreateVacancyRequest(_apartmentId, Farvardin1404.AddYears(20), null, null),
        "buildings/sample-tower/people/vacancies/{vacancy}/update" => new UpdateVacancyRequest(Farvardin1403, Farvardin1403.AddDays(1), null),
        _ => null,
    };
}
