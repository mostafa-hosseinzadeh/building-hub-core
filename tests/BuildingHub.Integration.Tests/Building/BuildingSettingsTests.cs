using System.Net;
using BuildingHub.Contracts.Building;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Integration.Tests.Building;

/// <summary>Building settings (R-0001 FR-1). Its own class, because it makes the building live.</summary>
public sealed class BuildingSettingsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private AppHost _host = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(postgres);
        await SetupData.RunAsync(_host);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Settings_changes_are_audited_and_the_go_live_date_is_fixed_once_live()
    {
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);

        var changed = await admin.PostOkAsync<BuildingResponse>(
            "building/settings",
            new UpdateBuildingSettingsRequest("Renamed Tower", null, null, new DateOnly(2026, 4, 1), CurrencyUnit.Irr, DigitStyle.Persian));

        Assert.Equal(("Renamed Tower", "Asia/Tehran", CurrencyUnit.Irr, DigitStyle.Persian), (changed.Name, changed.TimeZone, changed.DefaultCurrencyUnit, changed.DefaultDigits));
        Assert.True(await _host.WithDbAsync(db => db.AuditEvents.AnyAsync(e => e.Action == "building.settings_changed" && e.ActingRole == "Administrator")));

        await _host.WithDbAsync(db => db.Database.ExecuteSqlRawAsync("""UPDATE "Building"."Building" SET "IsLive" = true""", TestContext.Current.CancellationToken));
        using var moved = await admin.PostAsync(
            "building/settings",
            new UpdateBuildingSettingsRequest("Renamed Tower", null, null, new DateOnly(2026, 5, 1), CurrencyUnit.Irr, DigitStyle.Persian));
        var problem = await ApiClient.AssertProblemAsync(moved, HttpStatusCode.BadRequest, "validation.invalid_request");
        Assert.Contains("building.already_live", problem.GetRawText(), StringComparison.Ordinal);
    }
}
