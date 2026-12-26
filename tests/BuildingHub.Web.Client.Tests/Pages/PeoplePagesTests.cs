using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.People;
using BuildingHub.Web.Client.Features.People;
using Bunit;

namespace BuildingHub.Web.Client.Tests.Pages;

/// <summary>People and occupancy (R-0002; prototypes/m1/people.html, apartment.html, my-home.html).</summary>
public sealed class PeoplePagesTests() : ClientTestContext("en")
{
    private static readonly ApartmentSummary Five = new(5, "5", null, null, true, 120m, 1, 0, 1m);
    private static readonly PartySummary Maryam = new(11, PartyKind.Real, "Maryam", "Sample", null, "Maryam Sample", "+989120000102", null, null, true, true);
    private static readonly DateOnly Start = new(2026, 3, 21);

    private void Occupancy(params TenureSummary[] tenures)
    {
        Api.Json("GET buildings/sample-tower/apartments", new PagedList<ApartmentSummary>([Five], 1, 200, 1))
           .Json("GET buildings/sample-tower/people/parties", new PagedList<PartySummary>([Maryam], 1, 200, 1))
           .Json("GET buildings/sample-tower/people/tenures", new PagedList<TenureSummary>(tenures, 1, 100, tenures.Length))
           .Json("GET buildings/sample-tower/people/headcounts", Array.Empty<HeadcountItem>())
           .Json("GET buildings/sample-tower/people/vacancies", Array.Empty<VacancyItem>())
           .Json("GET buildings/sample-tower/people/occupancy", new OccupancyResponse(5, []));
    }

    [Fact]
    public async Task A_residency_without_a_contact_is_named_by_its_apartment_r0002_ac4()
    {
        await SignInAsync(2, Role.Manager);
        Occupancy(
            new TenureSummary(1, 5, "5", TenureKind.Residency, Start, null, null, null, []),
            new TenureSummary(2, 5, "5", TenureKind.Ownership, Start, null, null, null, [new CoOwnerItem(11, "Maryam Sample", 100)]));

        var page = Render<OccupancyPage>();

        page.WaitForAssertion(() => Assert.Contains("Resident of apartment 5", page.Markup, StringComparison.Ordinal));
        Assert.Contains("no contact", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Maryam Sample 100%", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_overlapping_residency_is_refused_with_the_reason_r0002_ac2()
    {
        await SignInAsync(2, Role.Manager);
        Occupancy(new TenureSummary(1, 5, "5", TenureKind.Residency, Start, null, null, null, []));
        Api.Problem("POST buildings/sample-tower/people/tenures", HttpStatusCode.Conflict, ErrorCodes.TenureOverlap);
        var page = Render<OccupancyPage>();
        page.WaitForAssertion(() => Assert.Contains("Resident of apartment 5", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "New residency");
        await ClickAsync(page, "Save");

        Assert.Contains("overlaps another one of the same kind", page.Find("[role=dialog]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_auditor_reads_occupancy_without_changing_it()
    {
        await SignInAsync(3, Role.Auditor);
        Occupancy(new TenureSummary(1, 5, "5", TenureKind.Residency, Start, null, null, null, []));

        var page = Render<OccupancyPage>();

        page.WaitForAssertion(() => Assert.Contains("Resident of apartment 5", page.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("New residency", page.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain(Api.Requests, r => r.Path.StartsWith("buildings/sample-tower/people/parties", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_national_code_with_a_wrong_check_digit_is_reported_under_its_field()
    {
        await SignInAsync(2, Role.Manager);
        Api.Json("GET buildings/sample-tower/people/parties", new PagedList<PartySummary>([Maryam], 1, 50, 1))
           .Problem("POST buildings/sample-tower/people/parties", HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest, ("nationalCode", ErrorCodes.InvalidFormat));
        var page = Render<PeoplePage>();
        page.WaitForAssertion(() => Assert.Contains("Maryam Sample", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Add person");
        await TypeAsync(page, "First name", "Reza");
        await TypeAsync(page, "Last name", "Sample");
        await TypeAsync(page, "National code (optional)", "0012345678");
        await ClickAsync(page, "Save");

        Assert.Contains("The format is not valid.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_resident_sees_only_their_own_apartments_r0004_fr5()
    {
        await SignInAsync(21, Role.Resident);
        Api.Json("GET buildings/sample-tower/people/parties", new PagedList<PartySummary>([Maryam], 1, 50, 1))
           .Json("GET buildings/sample-tower/people/tenures", new PagedList<TenureSummary>(
           [
               new(1, 5, "5", TenureKind.Residency, Start, new DateOnly(2026, 6, 21), 11, "Maryam Sample", []),
               new(2, 8, "8", TenureKind.Residency, new DateOnly(2026, 6, 22), null, 99, "Someone Else", []),
           ], 1, 100, 2))
           .Json("GET buildings/sample-tower/people/headcounts", new[] { new HeadcountItem(1, 5, Start, null, 3) })
           .Json("GET buildings/sample-tower/ledger/opening-balances/own", new OwnOpeningBalances(Start, []));

        var page = Render<MyHomePage>();

        page.WaitForAssertion(() => Assert.Contains("Apartment 5", page.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Apartment 8", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Maryam Sample", page.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Opening", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "R-0032.AC-5")]
    public async Task A_resident_sees_their_opening_debt_and_what_a_correction_changed()
    {
        await SignInAsync(21, Role.Resident);
        var debt = new OwnOpeningItem(1, 5, OwnOpeningKind.Debt, FundCode.ResidentOperating, 3_000_000, 0, Start.AddDays(-60), null);
        Api.Json("GET buildings/sample-tower/people/parties", new PagedList<PartySummary>([Maryam], 1, 50, 1))
           .Json("GET buildings/sample-tower/people/tenures", new PagedList<TenureSummary>([new(1, 5, "5", TenureKind.Residency, Start, null, 11, "Maryam Sample", [])], 1, 100, 1))
           .Json("GET buildings/sample-tower/people/headcounts", Array.Empty<HeadcountItem>());

        var page = Show(debt);
        Assert.Contains("Opening debt", page, StringComparison.Ordinal);
        Assert.Contains("3,000,000", page, StringComparison.Ordinal);
        Assert.Contains("talk to the building", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Left", page, StringComparison.Ordinal);
        Assert.DoesNotContain("corrected", page, StringComparison.Ordinal);

        page = Show(debt with { Amount = 2_500_000, Paid = 1_000_000, Correction = new(Start.AddDays(1), 3_000_000) });
        Assert.Contains("1,500,000", page, StringComparison.Ordinal);
        Assert.Contains("The manager corrected this amount on", page, StringComparison.Ordinal);
        Assert.Contains("3,000,000", page, StringComparison.Ordinal);

        page = Show(debt with { Paid = 3_000_000 }, debt with { Kind = OwnOpeningKind.Credit, Amount = 700, OwedSince = null, Correction = new(Start.AddDays(1), 0) });
        Assert.Contains("badge ok\">Paid", page, StringComparison.Ordinal);
        Assert.Contains("Opening prepayment", page, StringComparison.Ordinal);
        Assert.Contains("The manager added this on", page, StringComparison.Ordinal);

        string Show(params OwnOpeningItem[] items)
        {
            Api.Json("GET buildings/sample-tower/ledger/opening-balances/own", new OwnOpeningBalances(Start, items));
            var home = Render<MyHomePage>();
            home.WaitForAssertion(() => Assert.Contains("Apartment", home.Markup, StringComparison.Ordinal));
            return home.Markup;
        }
    }
}
