using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Web.Client.Features.Access;
using BuildingHub.Web.Client.Features.Start;
using BuildingHub.Web.Client.Layout;
using BuildingHub.Web.Client.Session;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingHub.Web.Client.Tests.Pages;

/// <summary>The building switcher, the first route, the installation's month basis and the read-only banner (R-0023
/// FR-1, FR-3, FR-5, FR-8, FR-10; R-0026; prototypes/m1t/switcher.html, building-setup.html, install.html,
/// readonly.html).</summary>
public sealed class BuildingAccessPagesTests() : ClientTestContext("en")
{
    private async Task SignInWithAsync(params SessionBuilding[] buildings)
    {
        Api.Json("GET access/session", new SessionResponse(true, 3, "Sara Sample", [], buildings, false, false, "csrf-token", null, false));
        await Services.GetRequiredService<SessionState>().LoadAsync(Xunit.TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_building_without_a_route_offers_its_manager_to_set_it()
    {
        await SignInWithAsync(new SessionBuilding(1, "sample-tower", "Sample Tower", BuildingStatus.Active), new SessionBuilding(7, null, "New Building", BuildingStatus.Active));

        var page = Render<StartPage>();

        Assert.Contains("Choose a building", page.Markup, StringComparison.Ordinal);
        Assert.Contains("href=\"account/buildings/7/route\"", page.Markup, StringComparison.Ordinal);
        Assert.Contains("href=\"sample-tower\"", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_route_is_set_once_and_a_taken_route_is_shown_under_the_field()
    {
        await SignInWithAsync(new SessionBuilding(7, null, "New Building", BuildingStatus.Active));
        Api.Problem("POST access/buildings/7/route", System.Net.HttpStatusCode.Conflict, ErrorCodes.InvalidRequest, ("route", "tenancy.route_taken"));
        var page = Render<BuildingRoutePage>(p => p.Add(x => x.Id, 7L));
        Assert.Contains("New Building", page.Markup, StringComparison.Ordinal);

        await TypeAsync(page, "Address in the site", "Sample-Tower ");
        await ClickAsync(page, "Save the address");

        Assert.Contains("\"route\":\"Sample-Tower\"", Api.Posts("access/buildings/7/route").Single().Body, StringComparison.Ordinal);
        page.WaitForAssertion(() => Assert.Contains("Another building already uses this address.", page.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_building_that_has_its_route_is_not_offered_again()
    {
        await SignInWithAsync(new SessionBuilding(1, "sample-tower", "Sample Tower", BuildingStatus.Active));

        var page = Render<BuildingRoutePage>(p => p.Add(x => x.Id, 1L));

        Assert.Contains("already has an address", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Setup_sends_the_month_basis_chosen()
    {
        await SignedOutAsync(setupRequired: true);
        Api.Json("POST setup", new SetupResponse(1));
        var page = Render<SetupPage>();

        await ClickAsync(page, "Continue");
        Assert.Contains("Jalali months", page.Markup, StringComparison.Ordinal);
        await page.InvokeAsync(() => page.FindAll("input[type=radio]")[1].Change(true));
        await ClickAsync(page, "Continue");
        await TypeAsync(page, "Display name", "Admin Sample");
        await TypeAsync(page, "Mobile phone number", "09120000100");
        await TypeAsync(page, "Password", "a long sample password");
        await ClickAsync(page, "Set up");

        Assert.Contains("\"monthBasis\":\"Gregorian\"", Api.Posts("setup").Single().Body, StringComparison.Ordinal);
        page.WaitForAssertion(() => Assert.Contains("Next steps", page.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_administrator_reading_a_building_sees_why_nothing_can_change()
    {
        await SignInAsync(1, Role.Administrator);
        Api.Json($"GET buildings/{SampleRoute}/access/session", new BuildingSessionResponse(SampleRoute, "Sample Tower", [], BuildingStatus.Active, ReadOnly: true));
        var session = Services.GetRequiredService<SessionState>();
        session.Leave();
        await session.EnterAsync(SampleRoute, Xunit.TestContext.Current.CancellationToken);

        var banner = Render<BuildingBanner>();

        Assert.Contains("You read this building as the administrator", banner.Markup, StringComparison.Ordinal);
        Assert.False(session.CanChange(Role.Manager));
    }

    [Fact]
    public async Task An_archived_building_says_so_to_its_members()
    {
        await SignInAsync(2, Role.Manager);
        Api.Json($"GET buildings/{SampleRoute}/access/session", new BuildingSessionResponse(SampleRoute, "Sample Tower", [Role.Manager], BuildingStatus.Archived, ReadOnly: true));
        var session = Services.GetRequiredService<SessionState>();
        session.Leave();
        await session.EnterAsync(SampleRoute, Xunit.TestContext.Current.CancellationToken);

        var banner = Render<BuildingBanner>();

        Assert.Contains("This building is archived", banner.Markup, StringComparison.Ordinal);
        Assert.False(session.CanChange(Role.Manager));
    }

    [Fact]
    public async Task A_suspended_building_in_its_read_only_period_shows_until_when_and_why()
    {
        await SignInAsync(2, Role.Manager);
        var until = new DateTimeOffset(2027, 1, 18, 8, 0, 0, TimeSpan.Zero);
        Api.Json(
            $"GET buildings/{SampleRoute}/access/session",
            new BuildingSessionResponse(SampleRoute, "Sample Tower", [Role.Manager], BuildingStatus.Suspended, ReadOnly: true, StatusReason: "Unpaid hosting", ReadOnlyUntil: until));
        var session = Services.GetRequiredService<SessionState>();
        session.Leave();
        await session.EnterAsync(SampleRoute, Xunit.TestContext.Current.CancellationToken);

        var banner = Render<BuildingBanner>();

        Assert.Contains("it is read-only until", banner.Markup, StringComparison.Ordinal);
        Assert.Contains("Reason: Unpaid hosting", banner.Markup, StringComparison.Ordinal);
        Assert.False(session.CanChange(Role.Manager));
    }

    [Fact]
    public async Task A_closed_suspended_building_keeps_the_reason_for_its_members()
    {
        await SignInAsync(2, Role.Manager);
        Api.Json(
            $"GET buildings/{SampleRoute}/access/session",
            new { code = "tenancy.building_suspended", reason = "Unpaid hosting" },
            System.Net.HttpStatusCode.Forbidden);
        var session = Services.GetRequiredService<SessionState>();
        session.Leave();

        Assert.False(await session.EnterAsync(SampleRoute, Xunit.TestContext.Current.CancellationToken));

        Assert.Equal(("tenancy.building_suspended", "Unpaid hosting"), (session.LoadProblem?.Code, session.LoadProblem?.Reason));
    }
}
