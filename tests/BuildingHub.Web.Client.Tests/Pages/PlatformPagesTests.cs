using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Messaging;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Web.Client.Components;
using BuildingHub.Web.Client.Features.Platform;
using Bunit;
using Microsoft.AspNetCore.Components;

namespace BuildingHub.Web.Client.Tests.Pages;

/// <summary>The administrator's buildings and platform settings (R-0023 FR-4, FR-6, FR-9 to FR-11; R-0021 FR-1;
/// prototypes/m1t/buildings.html, platform.html).</summary>
public sealed class PlatformPagesTests() : ClientTestContext("en")
{
    private static readonly PlatformBuildingSummary Tower =
        new(1, "sample-tower", "Sample Tower", BuildingStatus.Active, "Maryam Sample", 24, 31, 120L * 1024 * 1024, null);

    private static readonly PlatformBuildingSummary Unrouted =
        new(2, null, "Hypothetical Building", BuildingStatus.Active, "Sara Sample", 0, 1, 0, null);

    private static PlatformBuildingDetails Details(PlatformBuildingSummary building, string? reason = null) => new(
        building,
        reason,
        null,
        null,
        [new BuildingRouteItem("sample-tower", true, DateTimeOffset.UnixEpoch, null), new BuildingRouteItem("sample-bldg", false, DateTimeOffset.UnixEpoch, null)]);

    [Fact]
    public async Task Buildings_without_a_route_are_listed_and_the_status_filter_is_sent()
    {
        await SignInAsync(1, Role.Administrator);
        Api.Json("GET platform/buildings", new PagedList<PlatformBuildingSummary>([Tower, Unrouted], 1, 50, 2));

        var page = Render<PlatformBuildingsPage>();
        page.WaitForAssertion(() => Assert.Contains("Hypothetical Building", page.Markup, StringComparison.Ordinal));
        Assert.Contains("No address yet", page.Markup, StringComparison.Ordinal);
        Assert.Contains("120 MB", page.Markup, StringComparison.Ordinal);

        await ChooseAsync(page, "Status", "Suspended");
        await ClickAsync(page, "Search");

        Assert.Contains("status=Suspended", Api.Requests.Last(r => r.Path.StartsWith("platform/buildings", StringComparison.Ordinal)).Path, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Only_the_administrator_sees_the_buildings()
    {
        await SignInAsync(2, Role.Manager);

        var page = Render<PlatformBuildingsPage>();

        Assert.Contains("Not available to you", page.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain(Api.Requests, r => r.Path.StartsWith("platform/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Suspending_needs_a_reason_and_sends_the_read_only_period()
    {
        await SignInAsync(1, Role.Administrator);
        Api.Json("GET platform/buildings/1", Details(Tower))
           .Json("POST platform/buildings/1/suspend", Details(Tower with { Status = BuildingStatus.Suspended }, "Asked for in ticket 22"));
        var page = Render<PlatformBuildingPage>(p => p.Add(x => x.Id, 1L));
        page.WaitForAssertion(() => Assert.Contains(">sample-bldg<", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Suspend");
        await ClickAsync(page, "Suspend");
        Assert.Contains("Required.", page.Markup, StringComparison.Ordinal);
        Assert.Empty(Api.Posts("platform/buildings/1/suspend"));

        Assert.Equal("30", page.Find("#suspend-days").GetAttribute("value"));
        await TypeAsync(page, "Reason (shown to the building's members)", "Asked for in ticket 22");
        await TypeAsync(page, "Read-only period (days)", "۱۰");
        await ClickAsync(page, "Suspend");

        var body = Api.Posts("platform/buildings/1/suspend").Single().Body;
        Assert.Contains("\"reason\":\"Asked for in ticket 22\"", body, StringComparison.Ordinal);
        Assert.Contains("\"readOnlyDays\":10", body, StringComparison.Ordinal);
        page.WaitForAssertion(() => Assert.Contains("The building is suspended.", page.Markup, StringComparison.Ordinal));
        Assert.Contains("Reactivate", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_read_only_period_of_a_suspended_building_is_changed()
    {
        await SignInAsync(1, Role.Administrator);
        var since = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        var suspended = Details(Tower with { Status = BuildingStatus.Suspended }, "Unpaid") with { SuspendedAt = since, ReadOnlyUntil = since.AddDays(30) };
        Api.Json("GET platform/buildings/1", suspended)
           .Json("POST platform/buildings/1/suspension", suspended with { ReadOnlyUntil = since.AddDays(45) });
        var page = Render<PlatformBuildingPage>(p => p.Add(x => x.Id, 1L));
        page.WaitForAssertion(() => Assert.Contains("Change read-only period", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Change read-only period");
        Assert.Equal("30", page.Find("#period-days").GetAttribute("value"));
        await TypeAsync(page, "Read-only period (days)", "abc");
        await ClickAsync(page, "Save");
        Assert.Empty(Api.Posts("platform/buildings/1/suspension"));

        await TypeAsync(page, "Read-only period (days)", "45");
        await ClickAsync(page, "Save");

        Assert.Contains("\"readOnlyDays\":45", Api.Posts("platform/buildings/1/suspension").Single().Body, StringComparison.Ordinal);
        page.WaitForAssertion(() => Assert.Contains("The read-only period is changed.", page.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_file_limit_of_a_building_is_changed_and_set_back_to_the_default_r0017_fr1()
    {
        await SignInAsync(1, Role.Administrator);
        Api.Json("GET platform/buildings/1", Details(Tower))
           .Json("POST platform/buildings/1/file-limit", Details(Tower) with { MaxFileKilobytes = 2048 });
        var page = Render<PlatformBuildingPage>(p => p.Add(x => x.Id, 1L));
        page.WaitForAssertion(() => Assert.Contains("512 KB (default)", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Change file size limit");
        await TypeAsync(page, "Largest file (KB)", "99");
        await ClickAsync(page, "Save");
        Assert.Empty(Api.Posts("platform/buildings/1/file-limit"));
        await TypeAsync(page, "Largest file (KB)", "2048");
        await ClickAsync(page, "Save");

        Assert.Equal("{\"maxFileKilobytes\":2048}", Api.Posts("platform/buildings/1/file-limit").Single().Body);
        page.WaitForAssertion(() => Assert.Contains(">2 MB<", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Change file size limit");
        await TypeAsync(page, "Largest file (KB)", "");
        await ClickAsync(page, "Save");
        Assert.Equal("{\"maxFileKilobytes\":null}", Api.Posts("platform/buildings/1/file-limit").Last().Body);
    }

    [Fact]
    public async Task Archiving_sends_the_retention_chosen_after_confirmation()
    {
        await SignInAsync(1, Role.Administrator);
        JSInterop.Setup<bool>("confirm", _ => true).SetResult(true);
        Api.Json("GET platform/buildings/1", Details(Tower))
           .Json("POST platform/buildings/1/archive", Details(Tower with { Status = BuildingStatus.Archived }));
        var page = Render<PlatformBuildingPage>(p => p.Add(x => x.Id, 1L));
        page.WaitForAssertion(() => Assert.Contains("Archive", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Archive");
        await ChooseAsync(page, "Retention period", 5);
        await ClickAsync(page, "Archive");

        Assert.Contains("\"retentionYears\":5", Api.Posts("platform/buildings/1/archive").Single().Body, StringComparison.Ordinal);
        page.WaitForAssertion(() => Assert.Contains("The building is archived.", page.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_old_route_redirect_is_removed_after_confirmation()
    {
        await SignInAsync(1, Role.Administrator);
        JSInterop.Setup<bool>("confirm", _ => true).SetResult(true);
        Api.Json("GET platform/buildings/1", Details(Tower))
           .Json("POST platform/buildings/1/redirects/remove", new RouteResponse(1, "sample-tower"));
        var page = Render<PlatformBuildingPage>(p => p.Add(x => x.Id, 1L));
        page.WaitForAssertion(() => Assert.Contains("Remove redirect", page.Markup, StringComparison.Ordinal));

        await page.InvokeAsync(() => page.Find("button.link-button").Click());

        Assert.Contains("\"route\":\"sample-bldg\"", Api.Posts("platform/buildings/1/redirects/remove").Single().Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Platform_settings_are_saved_and_an_empty_token_is_not_sent()
    {
        await SignInAsync(1, Role.Administrator);
        Api.Json("GET platform/settings", new PlatformSettingsResponse(60, Messenger.Bale, null, null, 3))
           .Json("GET platform/bot", new BotSettingsResponse(false, false, null, null, null, BotDelivery.Webhook, true))
           .Json("POST platform/settings", new PlatformSettingsResponse(100, Messenger.Bale, null, null, 5));
        var page = Render<PlatformSettingsPage>();
        page.WaitForAssertion(() => Assert.Contains("Until the bot is set up", page.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Connect the bot", page.Markup, StringComparison.Ordinal);

        await TypeAsync(page, "Mobile lookups per manager per day", "۱۰۰");
        await TypeAsync(page, "Buildings a user may create", "5");
        await ClickAsync(page, "Save");

        var body = Api.Posts("platform/settings").Single().Body!;
        Assert.Contains("\"lookupLimitPerDay\":100", body, StringComparison.Ordinal);
        Assert.Contains("\"maxBuildingsPerUser\":5", body, StringComparison.Ordinal);
        Assert.Empty(Api.Posts("platform/bot"));
        page.WaitForAssertion(() => Assert.Contains("The settings are saved.", page.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_token_is_saved_then_the_bot_is_connected()
    {
        await SignInAsync(1, Role.Administrator);
        Api.Json("GET platform/settings", new PlatformSettingsResponse(60, Messenger.Bale, null, null, 3))
           .Json("GET platform/bot", new BotSettingsResponse(false, false, null, null, null, BotDelivery.Webhook, true))
           .Json("POST platform/bot", new BotSettingsResponse(true, false, null, null, null, BotDelivery.Webhook, true))
           .Json("POST platform/bot/connect", new BotSettingsResponse(true, false, "sample_bot", "https://ble.ir/sample_bot", DateTimeOffset.UnixEpoch, BotDelivery.Webhook, true));
        var page = Render<PlatformSettingsPage>();
        page.WaitForAssertion(() => Assert.Contains("Bot token", page.Markup, StringComparison.Ordinal));

        await TypeAsync(page, "Bot token", " 123:secret ");
        await ClickAsync(page, "Save token and proxy");
        Assert.Contains("\"token\":\"123:secret\"", Api.Posts("platform/bot").Single().Body, StringComparison.Ordinal);
        page.WaitForAssertion(() => Assert.Contains("Connect the bot", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Connect the bot");

        page.WaitForAssertion(() => Assert.Contains("The bot @sample_bot is connected.", page.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("123:secret", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_connection_says_what_to_check()
    {
        await SignInAsync(1, Role.Administrator);
        Api.Json("GET platform/settings", new PlatformSettingsResponse(60, Messenger.Bale, null, null, 3))
           .Json("GET platform/bot", new BotSettingsResponse(true, false, null, null, null, BotDelivery.Webhook, true))
           .Problem("POST platform/bot/connect", HttpStatusCode.Conflict, ErrorCodes.BotUnreachable);
        var page = Render<PlatformSettingsPage>();
        page.WaitForAssertion(() => Assert.Contains("Connect the bot", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Connect the bot");

        page.WaitForAssertion(() => Assert.Contains("Check the token and proxy", page.Markup, StringComparison.Ordinal));
    }

    /// <summary>Chooses a value in the drop-down with this label, as the select's change would.</summary>
    private static Task ChooseAsync<T>(IRenderedComponent<IComponent> cut, string label, T value)
    {
        var field = cut.FindComponents<ChoiceField<T>>().Last(f => f.Instance.Label == label);
        return cut.InvokeAsync(() => field.Instance.ValueChanged.InvokeAsync(value));
    }
}
