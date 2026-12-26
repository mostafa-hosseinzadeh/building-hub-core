using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Web.Client.Components;
using BuildingHub.Web.Client.Features.Building;
using Bunit;

namespace BuildingHub.Web.Client.Tests.Pages;

/// <summary>Apartments and building settings (R-0001 FR-1 to FR-3; prototypes/m1/apartments.html, settings.html).</summary>
public sealed class BuildingPagesTests() : ClientTestContext("en")
{
    private static readonly ApartmentSummary Five = new(5, "5", 2, null, true, 120.5m, 1, 0, 1.25m);

    private static PagedList<ApartmentSummary> List(params ApartmentSummary[] items) => new(items, 1, 50, items.Length);

    [Fact]
    public async Task Apartments_are_listed_with_todays_values_in_western_digits()
    {
        await SignInAsync(1, Role.Manager);
        Api.Json("GET buildings/sample-tower/apartments", List(Five));

        var page = Render<ApartmentsPage>();

        page.WaitForAssertion(() => Assert.Contains("1 apartments; values valid today.", page.Markup, StringComparison.Ordinal));
        Assert.Contains("120.5", page.Find("tbody").TextContent, StringComparison.Ordinal);
        Assert.Contains("1.25", page.Find("tbody").TextContent, StringComparison.Ordinal);
        Assert.Contains("active=true", Api.Requests.Last(r => r.Path.StartsWith("buildings/sample-tower/apartments", StringComparison.Ordinal)).Path, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_empty_list_says_so_and_offers_the_first_apartment()
    {
        await SignInAsync(1, Role.Manager);
        Api.Json("GET buildings/sample-tower/apartments", List());

        var page = Render<ApartmentsPage>();

        page.WaitForAssertion(() => Assert.Contains("No apartments here yet.", page.Markup, StringComparison.Ordinal));
        Assert.Contains("Add the first apartment", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_load_shows_the_reference_and_retry_loads_again()
    {
        await SignInAsync(1, Role.Manager);
        var calls = 0;
        Api.On("GET buildings/sample-tower/apartments", _ => ++calls == 1
            ? FakeApi.ProblemResponse(HttpStatusCode.InternalServerError, ErrorCodes.ServerError)
            : FakeApi.Respond(List(Five)));

        var page = Render<ApartmentsPage>();
        page.WaitForAssertion(() => Assert.Contains("c0ffee", page.Markup, StringComparison.Ordinal));
        await ClickAsync(page, "Try again");

        page.WaitForAssertion(() => Assert.Contains("120.5", page.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_auditor_reads_apartments_but_cannot_add_them()
    {
        await SignInAsync(2, Role.Auditor);
        Api.Json("GET buildings/sample-tower/apartments", List(Five));

        var page = Render<ApartmentsPage>();

        page.WaitForAssertion(() => Assert.Contains("120.5", page.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Add apartment", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_taken_number_is_reported_under_the_number_r0001_fr2()
    {
        await SignInAsync(1, Role.Manager);
        Api.Json("GET buildings/sample-tower/apartments", List(Five))
           .Problem("POST buildings/sample-tower/apartments", HttpStatusCode.Conflict, ErrorCodes.ApartmentNumberTaken);
        var page = Render<ApartmentsPage>();
        page.WaitForAssertion(() => Assert.Contains("120.5", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Add apartment");
        await TypeAsync(page, "Apartment number", "5");
        await TypeAsync(page, "Area (m²)", "80");
        await ClickAsync(page, "Save");

        Assert.Contains("Apartment 5 already exists.", page.Markup, StringComparison.Ordinal);
        Assert.Single(Api.Posts("buildings/sample-tower/apartments"));
    }

    [Fact]
    public async Task New_values_start_from_todays_and_carry_the_custom_ratio()
    {
        await SignInAsync(1, Role.Manager);
        var details = new ApartmentDetails(Five, [new(ApartmentMeasure.Ratio, 1.25m, new DateOnly(2026, 3, 21), null)]);
        Api.Json("GET buildings/sample-tower/apartments/5", details).Json("POST buildings/sample-tower/apartments/5/attributes", details);
        var page = Render<ApartmentPage>(p => p.Add(a => a.Id, 5));
        page.WaitForAssertion(() => Assert.Contains("Area, ratio, parking and storage", page.Markup, StringComparison.Ordinal));

        await TypeAsync(page, "Custom ratio", "x");
        Assert.Contains("Only for costs split by custom ratio.", Render<ApartmentMeasureFields>(p => p.Add(f => f.Draft, new ApartmentDraft())).Markup, StringComparison.Ordinal);
        await ClickAsync(page, "Record");
        Assert.Empty(Api.Posts("buildings/sample-tower/apartments/5/attributes"));

        await TypeAsync(page, "Custom ratio", "۲٫۵");
        var date = page.FindComponents<DateField>().Single().Instance;
        await page.InvokeAsync(() => date.ValueChanged.InvokeAsync(new DateOnly(2026, 9, 23)));
        await ClickAsync(page, "Record");

        var post = Assert.Single(Api.Posts("buildings/sample-tower/apartments/5/attributes"));
        Assert.Contains("\"ratio\":2.5", post.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Settings_are_for_the_manager_only()
    {
        await SignInAsync(2, Role.Auditor);

        var page = Render<SettingsPage>();

        Assert.Contains("Not available to you", page.Markup, StringComparison.Ordinal);
        Assert.Single(Api.Requests, r => r is { Method: "GET", Path: "buildings/sample-tower" }); // the session's own read only
    }

    [Fact]
    public async Task The_days_to_pay_a_charge_are_a_setting()
    {
        await SignInAsync(1, Role.Manager);
        Api.Json("POST buildings/sample-tower/settings", SampleBuilding with { ChargeDueDays = 15 });
        var page = Render<SettingsPage>();
        page.WaitForAssertion(() => Assert.Contains("Days to pay a charge", page.Markup, StringComparison.Ordinal));

        await TypeAsync(page, "Days to pay a charge", "366");
        await ClickAsync(page, "Save");
        Assert.Contains("from 0 to 365", page.Markup, StringComparison.Ordinal);
        Assert.Empty(Api.Posts("buildings/sample-tower/settings"));

        await TypeAsync(page, "Days to pay a charge", "15");
        await ClickAsync(page, "Save");

        Assert.Contains("\"chargeDueDays\":15", Assert.Single(Api.Posts("buildings/sample-tower/settings")).Body, StringComparison.Ordinal);
    }
}
