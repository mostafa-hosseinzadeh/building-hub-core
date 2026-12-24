using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Integration.Tests.Tenancy;

/// <summary>The administrator's buildings and settings (R-0023 FR-6, FR-9, FR-10, FR-11). Synthetic data only.</summary>
public sealed class PlatformTests(DatabaseFixture database) : IAsyncLifetime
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
        _manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _manager.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task The_list_shows_every_building_with_its_manager_and_counts_and_those_without_a_route()
    {
        await _manager.PostOkAsync<ApartmentDetails>($"buildings/{SetupData.Route}/apartments", new CreateApartmentRequest("1", 1, null, 80m, 1, 0, 1m, new DateOnly(2026, 3, 21)));
        await _manager.PostOkAsync<ApartmentDetails>($"buildings/{SetupData.Route}/apartments", new CreateApartmentRequest("2", 1, null, 80m, 1, 0, 1m, new DateOnly(2026, 3, 21)));
        var newId = await SetupData.CreateBuildingAsync(_host, _setup.ManagerUserId, SetupData.Building(route: null, name: "New Tower"));

        var list = await _admin.GetOkAsync<PagedList<PlatformBuildingSummary>>("platform/buildings");

        Assert.Equal(["New Tower", "Sample Tower"], list.Items.Select(b => b.Name));
        var sample = list.Items[1];
        Assert.Equal((SetupData.Route, BuildingStatus.Active, "Sample Manager", 2, 1), (sample.Route, sample.Status, sample.ManagerName, sample.Apartments, sample.Members));
        Assert.NotNull(sample.ManagerLastSignInAt);
        Assert.Equal((newId, (string?)null), (list.Items[0].Id, list.Items[0].Route));
        Assert.Equal(["Sample Tower"], (await _admin.GetOkAsync<PagedList<PlatformBuildingSummary>>("platform/buildings?search=sample")).Items.Select(b => b.Name));
        await ApiClient.AssertProblemAsync(await _admin.GetAsync("platform/buildings?status=closed"), HttpStatusCode.BadRequest, "validation.invalid_request");
        Assert.Equal(HttpStatusCode.Forbidden, (await _manager.GetAsync("platform/buildings")).StatusCode);
    }

    [Fact]
    public async Task A_suspended_building_is_read_only_for_its_period_then_closed_to_its_members_until_reactivated()
    {
        var suspended = await _admin.PostOkAsync<PlatformBuildingDetails>($"platform/buildings/{_setup.BuildingId}/suspend", new SuspendBuildingRequest("Requested by the manager"));

        Assert.Equal((BuildingStatus.Suspended, "Requested by the manager"), (suspended.Building.Status, suspended.StatusReason));
        Assert.Equal(suspended.SuspendedAt!.Value.AddDays(30), suspended.ReadOnlyUntil);
        Assert.Equal(HttpStatusCode.OK, (await _manager.GetAsync($"buildings/{SetupData.Route}/apartments")).StatusCode);
        using var write = await _manager.PostAsync($"buildings/{SetupData.Route}/apartments", new CreateApartmentRequest("9", 1, null, 80m, 1, 0, 1m, new DateOnly(2026, 3, 21)));
        await ApiClient.AssertProblemAsync(write, HttpStatusCode.Forbidden, "tenancy.building_read_only");
        var session = await _manager.GetOkAsync<BuildingSessionResponse>($"buildings/{SetupData.Route}/access/session");
        Assert.Equal((true, "Requested by the manager", suspended.ReadOnlyUntil), (session.ReadOnly, session.StatusReason, session.ReadOnlyUntil));

        var shorter = await _admin.PostOkAsync<PlatformBuildingDetails>($"platform/buildings/{_setup.BuildingId}/suspension", new SuspensionPeriodRequest(5));
        Assert.Equal(suspended.SuspendedAt.Value.AddDays(5), shorter.ReadOnlyUntil);
        using var tooLong = await _admin.PostAsync($"platform/buildings/{_setup.BuildingId}/suspension", new SuspensionPeriodRequest(366));
        await ApiClient.AssertProblemAsync(tooLong, HttpStatusCode.BadRequest, "validation.invalid_request");
        await _admin.PostOkAsync<PlatformBuildingDetails>($"platform/buildings/{_setup.BuildingId}/suspension", new SuspensionPeriodRequest(0));

        var closed = await ApiClient.AssertProblemAsync(await _manager.GetAsync($"buildings/{SetupData.Route}/apartments"), HttpStatusCode.Forbidden, "tenancy.building_suspended");
        Assert.Equal("Requested by the manager", closed.GetProperty("reason").GetString());
        Assert.Equal(BuildingStatus.Suspended, (await _manager.GetSessionAsync()).Buildings.Single().Status);
        Assert.Equal(HttpStatusCode.OK, (await _admin.GetAsync($"buildings/{SetupData.Route}/apartments")).StatusCode);
        using var twice = await _admin.PostAsync($"platform/buildings/{_setup.BuildingId}/suspend", new SuspendBuildingRequest("Again"));
        await ApiClient.AssertProblemAsync(twice, HttpStatusCode.Conflict, "tenancy.status_change_not_allowed");

        await _admin.PostOkAsync<PlatformBuildingDetails>($"platform/buildings/{_setup.BuildingId}/reactivate", null);

        Assert.Equal(HttpStatusCode.OK, (await _manager.GetAsync($"buildings/{SetupData.Route}/apartments")).StatusCode);
        var audit = await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters()
            .Where(e => e.Action.StartsWith("tenancy.building_")).OrderBy(e => e.Id).Select(e => new { e.Action, e.TenantId, e.ActingRole }).ToListAsync());
        Assert.Equal(
            [new { Action = "tenancy.building_suspended", TenantId = (long?)_setup.BuildingId, ActingRole = (string?)"Administrator" },
             new { Action = "tenancy.building_suspension_changed", TenantId = (long?)_setup.BuildingId, ActingRole = (string?)"Administrator" },
             new { Action = "tenancy.building_suspension_changed", TenantId = (long?)_setup.BuildingId, ActingRole = (string?)"Administrator" },
             new { Action = "tenancy.building_reactivated", TenantId = (long?)_setup.BuildingId, ActingRole = (string?)"Administrator" }],
            audit.Where(a => a.Action != "tenancy.building_created"));
    }

    [Fact]
    public async Task An_archived_building_is_read_only_for_its_members()
    {
        var archived = await _admin.PostOkAsync<PlatformBuildingDetails>($"platform/buildings/{_setup.BuildingId}/archive", new ArchiveBuildingRequest(2));

        Assert.Equal(BuildingStatus.Archived, archived.Building.Status);
        Assert.Equal(archived.ArchivedAt!.Value.AddYears(2), archived.DeleteAfter);
        Assert.Equal(HttpStatusCode.OK, (await _manager.GetAsync($"buildings/{SetupData.Route}/apartments")).StatusCode);
        using var write = await _manager.PostAsync($"buildings/{SetupData.Route}/apartments", new CreateApartmentRequest("9", 1, null, 80m, 1, 0, 1m, new DateOnly(2026, 3, 21)));
        await ApiClient.AssertProblemAsync(write, HttpStatusCode.Forbidden, "tenancy.building_read_only");
        var session = await _manager.GetOkAsync<BuildingSessionResponse>($"buildings/{SetupData.Route}/access/session");
        Assert.True(session.ReadOnly);
        Assert.Equal(BuildingStatus.Archived, session.Status);
        using var wrongPeriod = await _admin.PostAsync($"platform/buildings/{_setup.BuildingId}/archive", new ArchiveBuildingRequest(3));
        await ApiClient.AssertProblemAsync(wrongPeriod, HttpStatusCode.BadRequest, "validation.invalid_request");
    }

    [Fact]
    public async Task The_administrator_sets_the_lookup_limit_and_the_bot()
    {
        var defaults = await _admin.GetOkAsync<PlatformSettingsResponse>("platform/settings");
        Assert.Equal(new PlatformSettingsResponse(60, Messenger.Bale, null, null), defaults);

        var changed = await _admin.PostOkAsync<PlatformSettingsResponse>("platform/settings", new UpdatePlatformSettingsRequest(80, Messenger.Bale, "@sample_hub_bot"));

        Assert.Equal(new PlatformSettingsResponse(80, Messenger.Bale, "sample_hub_bot", "https://ble.ir/sample_hub_bot"), changed);
        using var invalid = await _admin.PostAsync("platform/settings", new UpdatePlatformSettingsRequest(0, Messenger.Telegram, "no spaces"));
        var problem = await ApiClient.AssertProblemAsync(invalid, HttpStatusCode.BadRequest, "validation.invalid_request");
        Assert.Contains("lookupLimitPerDay", problem.GetRawText(), StringComparison.Ordinal);
        Assert.Contains("botUserName", problem.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Forbidden, (await _manager.GetAsync("platform/settings")).StatusCode);
        Assert.Contains("platform.settings_changed", await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().Where(e => e.TenantId == null).Select(e => e.Action).ToListAsync()));
    }
}
