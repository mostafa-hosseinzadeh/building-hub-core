using System.Net;
using BuildingHub.Contracts.Building;
using BuildingHub.Domain.Access;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;

namespace BuildingHub.Integration.Tests.Building;

/// <summary>Who may read and change the building and its apartments, per role (R-0004 FR-3, NFR-1).</summary>
public sealed class BuildingAccessTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateOnly Start = new(2025, 3, 21);

    private AppHost _host = null!;
    private long _apartmentId;

    public static TheoryData<string, string> Writes => new()
    {
        { "building/settings", "settings" },
        { "building/apartments", "create" },
        { "building/apartments/{id}/update", "update" },
        { "building/apartments/{id}/attributes", "attributes" },
        { "building/apartments/{id}/deactivate", "deactivate" },
        { "building/apartments/{id}/activate", "activate" },
    };

    public static TheoryData<string> Reads => new() { "building", "building/apartments", "building/apartments/{id}" };

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(postgres);
        await SetupData.RunAsync(_host);
        await StaffAccounts.CreateAsync(_host, "auditor", Role.Auditor);
        await StaffAccounts.CreateAsync(_host, "plainuser", null);
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        _apartmentId = (await admin.PostOkAsync<ApartmentDetails>("building/apartments", new CreateApartmentRequest("1", 1, null, 80, 1, 1, Start))).Apartment.Id;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Theory]
    [MemberData(nameof(Writes))]
    public async Task Only_the_administrator_changes_the_building(string path, string kind)
    {
        using var manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
        using var auditor = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);
        using var plain = await StaffAccounts.SignInAsync(_host, "plainuser", StaffAccounts.Password);
        using var anonymous = _host.CreateClient();
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);

        foreach (var denied in new[] { manager, auditor, plain })
        {
            using var refused = await denied.PostAsync(Path(path), Body(kind));
            await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Forbidden, "access.forbidden_role");
        }

        using var unauthenticated = await anonymous.PostAsync(Path(path), Body(kind));
        await ApiClient.AssertProblemAsync(unauthenticated, HttpStatusCode.Unauthorized, "access.unauthenticated");
        using var allowed = await admin.PostAsync(Path(path), Body(kind));
        Assert.True(allowed.IsSuccessStatusCode, $"{path}: {(int)allowed.StatusCode} {await allowed.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
    }

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task Every_signed_in_user_reads_the_building(string path)
    {
        foreach (var (login, password) in new[]
        {
            ("admin", SetupData.AdminPassword),
            ("manager", SetupData.ManagerPassword),
            ("auditor", StaffAccounts.Password),
            ("plainuser", StaffAccounts.Password),
        })
        {
            using var client = await StaffAccounts.SignInAsync(_host, login, password);
            using var response = await client.GetAsync(Path(path));
            Assert.True(HttpStatusCode.OK == response.StatusCode, $"{login} {path}: {(int)response.StatusCode}");
        }

        using var anonymous = _host.CreateClient();
        await ApiClient.AssertProblemAsync(await anonymous.GetAsync(Path(path)), HttpStatusCode.Unauthorized, "access.unauthenticated");
    }

    [Fact]
    public async Task An_administrator_without_totp_must_enrol_first()
    {
        await StaffAccounts.CreateAsync(_host, "admin2", Role.Administrator);
        using var client = _host.CreateClient();
        await client.LoginAsync("admin2", StaffAccounts.Password);

        using var response = await client.PostAsync("building/apartments", Body("create"));

        await ApiClient.AssertProblemAsync(response, HttpStatusCode.Forbidden, "access.totp_enrolment_required");
    }

    private string Path(string path) => path.Replace("{id}", _apartmentId.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);

    private static object? Body(string kind) => kind switch
    {
        "settings" => new UpdateBuildingSettingsRequest("Sample Tower", null, null, new DateOnly(2026, 3, 21), CurrencyUnit.Irt, DigitStyle.Western),
        "create" => new CreateApartmentRequest("N" + Guid.NewGuid().ToString("N")[..8], 2, null, 70, 0, 0, Start),
        "update" => new UpdateApartmentRequest("1", 1, "note"),
        "attributes" => new SetApartmentAttributesRequest(80, 1, 1, Start),
        _ => null,
    };
}
