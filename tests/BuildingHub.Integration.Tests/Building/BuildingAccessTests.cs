using System.Net;
using BuildingHub.Contracts.Building;
using BuildingHub.Domain.Access;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;

namespace BuildingHub.Integration.Tests.Building;

/// <summary>Who may read and change the building and its apartments, per role (R-0004 FR-3, NFR-1; ADR 0020).</summary>
public sealed class BuildingAccessTests(DatabaseFixture database) : IAsyncLifetime
{
    private static readonly DateOnly Start = new(2025, 3, 21);

    private AppHost _host = null!;
    private long _apartmentId;
    private IReadOnlyList<BlockItem> _blocks = [];

    public static TheoryData<string, string> Writes => new()
    {
        { "buildings/sample-tower/settings", "settings" },
        { "buildings/sample-tower/apartments", "create" },
        { "buildings/sample-tower/apartments/{id}/update", "update" },
        { "buildings/sample-tower/apartments/{id}/attributes", "attributes" },
        { "buildings/sample-tower/apartments/{id}/deactivate", "deactivate" },
        { "buildings/sample-tower/apartments/{id}/activate", "activate" },
        { "buildings/sample-tower/apartments/{id}/move", "move" },
        { "buildings/sample-tower/blocks/divide", "divide" },
        { "buildings/sample-tower/blocks", "block" },
        { "buildings/sample-tower/blocks/{block}/rename", "block" },
        { "buildings/sample-tower/blocks/order", "order" },
        { "buildings/sample-tower/blocks/{block}/delete", "delete" },
    };

    public static TheoryData<string> Reads => new() { "buildings/sample-tower", "buildings/sample-tower/apartments", "buildings/sample-tower/apartments/{id}", "buildings/sample-tower/blocks" };

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        await SetupData.RunAsync(_host);
        await StaffAccounts.CreateAsync(_host, "auditor", Role.Auditor);
        await StaffAccounts.CreateAsync(_host, "plainuser", null);
        using var manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
        _apartmentId = (await manager.PostOkAsync<ApartmentDetails>("buildings/sample-tower/apartments", new CreateApartmentRequest("1", 1, null, 80, 1, 1, 1m, Start))).Apartment.Id;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Theory]
    [MemberData(nameof(Writes))]
    [Trait("AC", "R-0004.AC-1")]
    public async Task Only_the_manager_changes_the_building(string path, string kind)
    {
        using var manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
        using var auditor = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);
        using var plain = await StaffAccounts.SignInAsync(_host, "plainuser", StaffAccounts.Password);
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        using var anonymous = _host.CreateClient();

        // Every change of the blocks but the division needs a divided building; block C is empty.
        if (kind != "divide")
        {
            await manager.PostOkAsync<IReadOnlyList<BlockItem>>("buildings/sample-tower/blocks/divide", new DivideBuildingRequest("A", "B"));
            _blocks = await manager.PostOkAsync<IReadOnlyList<BlockItem>>("buildings/sample-tower/blocks", new SaveBlockRequest("C"));
        }

        using var refused = await auditor.PostAsync(Path(path), Body(kind));
        await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Forbidden, "access.forbidden_role");

        // A user without a role here does not learn that the building exists; the administrator reads it but changes
        // nothing (R-0004 AC-1, ADR 0020 revised).
        using var hidden = await plain.PostAsync(Path(path), Body(kind));
        await ApiClient.AssertProblemAsync(hidden, HttpStatusCode.NotFound, "tenancy.building_not_found");
        using var readOnly = await admin.PostAsync(Path(path), Body(kind));
        await ApiClient.AssertProblemAsync(readOnly, HttpStatusCode.Forbidden, "tenancy.building_read_only");

        using var unauthenticated = await anonymous.PostAsync(Path(path), Body(kind));
        await ApiClient.AssertProblemAsync(unauthenticated, HttpStatusCode.Unauthorized, "access.unauthenticated");
        using var allowed = await manager.PostAsync(Path(path), Body(kind));
        Assert.True(allowed.IsSuccessStatusCode, $"{path}: {(int)allowed.StatusCode} {await allowed.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
    }

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task Members_and_the_administrator_read_the_building_and_others_find_nothing(string path)
    {
        foreach (var (login, password, member) in new[]
        {
            ("manager", SetupData.ManagerPassword, true),
            ("auditor", StaffAccounts.Password, true),
            ("admin", SetupData.AdminPassword, true),
            ("plainuser", StaffAccounts.Password, false),
        })
        {
            using var client = await StaffAccounts.SignInAsync(_host, login, password);
            using var response = await client.GetAsync(Path(path));
            Assert.True((member ? HttpStatusCode.OK : HttpStatusCode.NotFound) == response.StatusCode, $"{login} {path}: {(int)response.StatusCode}");
        }

        using var anonymous = _host.CreateClient();
        await ApiClient.AssertProblemAsync(await anonymous.GetAsync(Path(path)), HttpStatusCode.Unauthorized, "access.unauthenticated");
    }

    [Fact]
    public async Task An_auditor_without_totp_must_enrol_first()
    {
        using var client = _host.CreateClient();
        await client.LoginAsync("auditor", StaffAccounts.Password);

        using var response = await client.GetAsync("buildings/sample-tower");

        await ApiClient.AssertProblemAsync(response, HttpStatusCode.Forbidden, "access.totp_enrolment_required");
    }

    [Fact]
    public async Task Before_enrolment_the_building_session_still_names_the_roles_there()
    {
        using var client = _host.CreateClient();
        await client.LoginAsync("auditor", StaffAccounts.Password);

        var session = await client.GetOkAsync<Contracts.Access.BuildingSessionResponse>("buildings/sample-tower/access/session");

        Assert.Equal([Contracts.Access.Role.Auditor], session.Roles);
    }

    private string Path(string path) => path
        .Replace("{id}", _apartmentId.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
        .Replace("{block}", _blocks.Count > 0 ? _blocks[^1].Id.ToString(System.Globalization.CultureInfo.InvariantCulture) : "0", StringComparison.Ordinal);

    private object? Body(string kind) => kind switch
    {
        "settings" => new UpdateBuildingSettingsRequest("Sample Tower", null, null, new DateOnly(2026, 3, 21), CurrencyUnit.Irt, DigitStyle.Western),
        "create" => new CreateApartmentRequest("N" + Guid.NewGuid().ToString("N")[..8], 2, null, 70, 0, 0, 1m, Start, _blocks[0].Id),
        "update" => new UpdateApartmentRequest("1", 1, "note"),
        "attributes" => new SetApartmentAttributesRequest(80, 1, 1, 1m, Start),
        "move" => new MoveApartmentRequest(_blocks[1].Id, "1"),
        "divide" => new DivideBuildingRequest("A", "B", [_apartmentId]),
        "block" => new SaveBlockRequest("D"),
        "order" => new OrderBlocksRequest([.. _blocks.Reverse().Select(b => b.Id)]),
        _ => null,
    };
}
