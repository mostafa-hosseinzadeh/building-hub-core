using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.People;
using BuildingHub.Web.Client.Components;
using BuildingHub.Web.Client.Features.Treasury;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.FluentUI.AspNetCore.Components;
using static BuildingHub.Web.Client.Tests.TreasurySamples;

namespace BuildingHub.Web.Client.Tests.Pages;

/// <summary>Providers and payment details in the client (R-0027 FR-1 to FR-9; prototypes/m3/providers.html). Synthetic data
/// only.</summary>
public sealed class ProviderPagesTests : FormTestContext
{
    private const string Providers = $"{InBuilding}people/providers";

    private IRenderedComponent<ProvidersPage> List()
    {
        var page = Render<ProvidersPage>();
        page.WaitForAssertion(() => Assert.Contains("Sample Elevator Co.", page.Markup, StringComparison.Ordinal));
        return page;
    }

    private IRenderedComponent<ProviderPage> Provider()
    {
        var page = Render<ProviderPage>(p => p.Add(x => x.Id, 7));
        page.WaitForAssertion(() => Assert.Contains("Pump repair", page.Markup, StringComparison.Ordinal));
        return page;
    }

    private static Task TickAsync(IRenderedComponent<IComponent> page, string label)
    {
        var box = page.FindComponents<FluentCheckbox>().Single(c => c.Instance.Label == label);
        return page.InvokeAsync(() => box.Instance.ValueChanged.InvokeAsync(true));
    }

    [Fact]
    public async Task Providers_are_searched_and_filtered_by_service_r0027_fr8()
    {
        await SignInAsync(1, Role.Auditor);
        Api.WithTreasury();
        var page = List();
        Assert.Contains("IR59 0990 0000 0000 0100 2003 01", page.Markup, StringComparison.Ordinal);
        Assert.False(HasButton(page, "New person"));

        await ChooseAsync<long>(page, "Service", id => id == 1);
        await TypeAsync(page, "Search by name", "Sample");
        await ClickAsync(page, "Search");

        Assert.Contains("search=Sample", Api.Requests[^1].Path, StringComparison.Ordinal);
        Assert.Contains("categoryId=1", Api.Requests[^1].Path, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_company_needs_a_service_and_shows_errors_at_their_fields()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury().Problem($"POST {Providers}", HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest, ("party.legalName", "validation.too_long"), ("contacts[0].phone", "validation.invalid"));
        var page = List();

        await ClickAsync(page, "New company");
        await page.InvokeAsync(() => page.FindComponents<TextField>().First(f => f.Instance.Label is "Name" or "Company name" or "Legal name" or "Name of the company or organisation").Instance.ValueChanged.InvokeAsync("Sample Pump Co."));
        await ClickAsync(page, "Save");
        Assert.Contains("Choose at least one service.", page.Markup, StringComparison.Ordinal);
        Assert.Empty(Api.Posts(Providers));
        await TickAsync(page, "Elevator servicing");
        await TypeAsync(page, "Role (optional)", "technician");
        await ClickAsync(page, "Save");
        Assert.Empty(Api.Posts(Providers));
        await page.InvokeAsync(() => page.FindComponents<TextField>().Last(f => f.Instance.Label == "Name").Instance.ValueChanged.InvokeAsync("Bahman Farzi"));
        await ClickAsync(page, "Save");

        Assert.Contains("\"categoryIds\":[1],\"contacts\":[{\"name\":\"Bahman Farzi\",\"role\":\"technician\"", Assert.Single(Api.Posts(Providers)).Body, StringComparison.Ordinal);
        Assert.True(page.FindComponents<TextField>().Count(f => f.Instance.Error is not null) >= 2);
        Api.Json($"POST {Providers}", new SaveProviderResponse(Company, [], [new PartyReference(8, "Sample Elevator")]));
        await ClickAsync(page, "Save");
        Assert.EndsWith("/sample-tower/providers/7", Uri, StringComparison.Ordinal);

        var saved = Provider();
        Assert.Contains("Other records may be the same one: Sample Elevator.", saved.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_person_of_the_building_becomes_a_provider_without_a_second_record_r0027_fr1()
    {
        await SignInAsync(1, Role.Manager);
        var person = new PartySummary(9, PartyKind.Real, "Karim", "Azmayeshi", null, "Karim Azmayeshi", "+989120000009", null, null, false, false);
        Api.WithTreasury().Json($"GET {InBuilding}people/parties", new PagedList<PartySummary>([person], 1, 50, 1))
           .Json($"POST {Providers}/9/update", new SaveProviderResponse(Company, [], []));
        var page = List();

        await ClickAsync(page, "New person");
        await page.InvokeAsync(() => page.FindComponents<RadioField<bool>>().Single().Instance.ValueChanged.InvokeAsync(true));
        await ClickAsync(page, "Save");
        Assert.Contains("Search and choose a record first.", page.Markup, StringComparison.Ordinal);
        await TypeAsync(page, "Search", "Karim");
        await ClickAsync(page, "Search");
        await PressAsync(page, "Karim Azmayeshi");
        await TickAsync(page, "Cleaning");
        await ClickAsync(page, "Save");

        Assert.Empty(Api.Posts(Providers));
        Assert.Contains("\"categoryIds\":[2]", Assert.Single(Api.Posts($"{Providers}/9/update")).Body, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "R-0027.AC-5")]
    public async Task A_provider_shows_its_numbers_with_their_warnings_and_what_was_paid()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury();

        var page = Provider();

        Assert.Contains("9999 0000 0000 1234", page.Markup, StringComparison.Ordinal);
        Assert.Contains("This is also a number of the manager, Sample User.", page.Markup, StringComparison.Ordinal);
        Assert.Contains("The check digits are wrong", page.Markup, StringComparison.Ordinal);
        Assert.Contains("12,000,000", page.Find("tr.total").TextContent, StringComparison.Ordinal);
        Assert.Contains(Api.Requests, r => r.Path.StartsWith($"{InBuilding}treasury/expenses?", StringComparison.Ordinal) && r.Path.Contains("providerId=7", StringComparison.Ordinal));
        Assert.Contains("sample-tower/expenses/41", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "R-0021.AC-12")]
    public async Task Payment_details_change_only_with_the_second_factor()
    {
        ApprovalInBot = true;
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury().Json($"POST {Providers}/7/payment-details/12/default", new[] { Default with { IsDefault = false }, Card with { IsDefault = true } })
           .Json($"POST {Providers}/7/payment-details", new[] { Default, Card })
           .Json($"POST {InBuilding}access/approvals", new ApprovalResponse(9, ApprovalState.Waiting, DateTimeOffset.UtcNow.AddMinutes(5)))
           .Json($"GET {InBuilding}access/approvals/9", new ApprovalResponse(9, ApprovalState.Approved, DateTimeOffset.UtcNow.AddMinutes(5)));
        var page = Provider();

        await page.FindAll("button").First(b => b.TextContent.Trim() == "Make default").ClickAsync(new());
        await ClickAsync(page, "Make default");
        Assert.Empty(Api.Posts($"{Providers}/7/payment-details/12/default"));
        await ClickAsync(page, "Approve in the bot");
        Assert.Equal("{\"action\":\"MakeDefaultPaymentDetail\",\"targetId\":12}", Api.Posts($"{InBuilding}access/approvals").Last().Body);
        Assert.Contains("\"approvalId\":9", Assert.Single(Api.Posts($"{Providers}/7/payment-details/12/default")).Body, StringComparison.Ordinal);

        await ClickAsync(page, "Add payment details");
        await ClickAsync(page, "Approve in the bot");
        Assert.Single(Api.Posts($"{InBuilding}access/approvals"));
        Assert.Contains("Required.", page.Markup, StringComparison.Ordinal);
        await TypeAsync(page, "IBAN", "IR580990000000000100200301");
        Assert.Contains("The check digits of this number are wrong", page.Markup, StringComparison.Ordinal);
        await ClickAsync(page, "Approve in the bot");
        Assert.Equal("{\"action\":\"AddPaymentDetail\",\"targetId\":7}", Api.Posts($"{InBuilding}access/approvals").Last().Body);
        Assert.Single(Api.Posts($"{Providers}/7/payment-details"));
    }

    [Fact]
    public async Task Another_record_of_the_company_is_merged_into_this_one_r0027_fr3()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury().Json($"POST {InBuilding}people/parties/8/merge", Company.Party);
        var page = Provider();

        await ClickAsync(page, "Merge with another company");
        Assert.Equal([8L], page.FindComponents<ChoiceField<ProviderSummary>>().Single().Instance.Items.Select(p => p.Id));
        await ClickAsync(page, "Merge");
        Assert.Empty(Api.Posts($"{InBuilding}people/parties/8/merge"));
        await TypeAsync(page, "The app's six-digit code", "123456");
        await ClickAsync(page, "Merge");

        Assert.Contains("7", Assert.Single(Api.Posts($"{InBuilding}people/parties/8/merge")).Body, StringComparison.Ordinal);
        Assert.Contains("“Sample Elevator” was merged into this company.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "R-0027.AC-4")]
    public async Task The_auditor_is_told_about_changed_numbers_and_the_administrator_sees_the_last_digits()
    {
        await SignInAsync(1, Role.Auditor);
        Api.WithTreasury().Json($"GET {InBuilding}people/payment-detail-changes", new PaymentDetailChange[]
        {
            new(Moment, Moment.AddDays(30), "Sample User", PaymentDetailAction.Changed, 7, "Sample Elevator Co.", new(BankNumberKind.Iban, "0301"), new(BankNumberKind.Iban, "0402"), true),
        });
        var page = Provider();
        page.WaitForAssertion(() => Assert.Contains("0402", page.Find("ul.notices").TextContent, StringComparison.Ordinal));
        Assert.False(HasButton(page, "Add payment details"));

        await SignInAsync(1, Role.Administrator);
        Api.Json($"GET {Providers}/7", Company with { PaymentDetails = [Default with { Number = null }] });
        var masked = Provider();
        Assert.Contains("•••• 0301", masked.Markup, StringComparison.Ordinal);
        Assert.Empty(masked.FindAll("ul.notices"));
    }
}
