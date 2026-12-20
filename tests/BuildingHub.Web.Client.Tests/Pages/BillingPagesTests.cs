using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Billing;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Support;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Web.Client.Components;
using BuildingHub.Web.Client.Features.Billing;
using BuildingHub.Web.Client.Features.Support;
using BuildingHub.Web.Client.Layout;
using BuildingHub.Web.Client.Session;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;

namespace BuildingHub.Web.Client.Tests.Pages;

/// <summary>Subscriptions (R-0026 FR-1 to FR-9, AC-1, AC-2, AC-2b; prototypes/m1t/subscription.html, billing.html,
/// readonly.html). Synthetic data only.</summary>
public sealed class BillingPagesTests() : ClientTestContext("en")
{
    private const string Subscription = "buildings/sample-tower/billing/subscription";

    private static readonly DateOnly Today = new(2026, 12, 20);

    private static readonly SubscriptionStatusItem Trial = new(SubscriptionState.Trial, new DateOnly(2027, 1, 2), null, new DateOnly(2027, 1, 2), null, 13);

    private static readonly SubscriptionOffer Monthly = new(PeriodKind.Monthly, 100_000, 2_400_000, new DateOnly(2027, 1, 3), new DateOnly(2027, 2, 2));

    private static readonly SubscriptionOffer Quarterly = new(PeriodKind.Quarterly, 100_000, 7_200_000, new DateOnly(2027, 1, 3), new DateOnly(2027, 4, 2));

    private static SubscriptionClaimItem Claim(ClaimState state = ClaimState.Submitted, long? periodId = null) =>
        new(5, 1, "sample-tower", "Sample Tower", PeriodKind.Quarterly, 24, 100_000, 7_200_000, 7_000_000, Today, "123456789012", null, Today, DateTimeOffset.UnixEpoch, 27, state, null, null, periodId);

    private static SubscriptionResponse Response(params SubscriptionClaimItem[] claims) =>
        new(Trial, MonthBasis.Jalali, 24, [Monthly, Quarterly], claims, [], new DepositAccountItem("IR220000000000000000000001", "Sample Operator"));

    private static Task TypeAreaAsync(IRenderedComponent<IComponent> cut, string label, string value)
    {
        var field = cut.FindComponents<TextAreaField>().Last(f => f.Instance.Label == label);
        return cut.InvokeAsync(() => field.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync(value));
    }

    private static Task ChooseAsync<T>(IRenderedComponent<IComponent> cut, string label, T value)
    {
        var field = cut.FindComponents<ChoiceField<T>>().Last(f => f.Instance.Label == label);
        return cut.InvokeAsync(() => field.Instance.ValueChanged.InvokeAsync(value));
    }

    private static Task AmountAsync(IRenderedComponent<IComponent> cut, string label, string text)
    {
        var field = cut.FindComponents<MoneyInput>().Single(f => f.Instance.Label == label);
        return cut.InvokeAsync(() => field.FindComponent<FluentTextInput>().Instance.ValueChanged.InvokeAsync(text));
    }

    /// <summary>Enters the sample building again with this subscription notice in its session.</summary>
    private async Task NoticeAsync(Role role, SubscriptionNotice notice)
    {
        Api.Json($"GET buildings/{SampleRoute}/access/session", new BuildingSessionResponse(SampleRoute, "Sample Tower", [role], BuildingStatus.Active, false, notice));
        var session = Services.GetRequiredService<SessionState>();
        session.Leave();
        await session.EnterAsync(SampleRoute, Xunit.TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_manager_sees_the_fee_for_the_active_apartments_r0026_ac2b()
    {
        await SignInAsync(2, Role.Manager);
        Api.Json($"GET {Subscription}", Response());

        var page = Render<SubscriptionPage>();

        page.WaitForAssertion(() => Assert.Contains("7,200,000", page.Markup, StringComparison.Ordinal));
        Assert.Contains("Fee for 24 apartments", page.Markup, StringComparison.Ordinal);
        Assert.Contains("IR22 0000 0000 0000 0000 0000 01", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Sample Operator", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Trial", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Register a payment", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Registering_a_payment_sends_the_period_amount_date_and_reference_r0026_fr4()
    {
        await SignInAsync(2, Role.Manager);
        Api.Json($"GET {Subscription}", Response())
           .Json("POST buildings/sample-tower/billing/claims", Claim());
        var page = Render<SubscriptionPage>();
        page.WaitForAssertion(() => Assert.Contains("Register a payment", page.Markup, StringComparison.Ordinal));
        await ClickAsync(page, "Register a payment");

        await ChooseAsync(page, "Period", PeriodKind.Quarterly);
        Assert.Equal(7_200_000, page.FindComponents<MoneyInput>().Single().Instance.Value);
        await ClickAsync(page, "Register a payment");
        Assert.Contains("Required.", page.Markup, StringComparison.Ordinal);
        Assert.Empty(Api.Posts("buildings/sample-tower/billing/claims"));

        await AmountAsync(page, "Amount paid (rials)", "۷٬۰۰۰٬۰۰۰");
        await TypeAsync(page, "Reference", "123456789012");
        await ClickAsync(page, "Register a payment");

        var body = Api.Posts("buildings/sample-tower/billing/claims").Single().Body;
        Assert.Contains("\"kind\":\"Quarterly\"", body, StringComparison.Ordinal);
        Assert.Contains("\"amount\":7000000", body, StringComparison.Ordinal);
        Assert.Contains("\"reference\":\"123456789012\"", body, StringComparison.Ordinal);
        Assert.Contains("\"paidOn\":\"", body, StringComparison.Ordinal);
        Assert.Contains("with ticket 27 for the administrator", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_open_claim_points_to_its_ticket_and_an_accepted_one_has_a_receipt()
    {
        await SignInAsync(2, Role.Manager);
        var accepted = Claim(ClaimState.Accepted, periodId: 9) with { Id = 4, TicketId = 21 };
        Api.Json($"GET {Subscription}", Response(Claim(), accepted) with
        {
            Periods = [new SubscriptionPeriodItem(9, 4, PeriodKind.Quarterly, new DateOnly(2026, 9, 23), new DateOnly(2026, 12, 21), 7_200_000, 7_200_000, DateTimeOffset.UnixEpoch)],
        });

        var page = Render<SubscriptionPage>();

        page.WaitForAssertion(() => Assert.Contains("Your payment is waiting for the administrator.", page.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain(page.FindComponents<FluentButton>(), b => b.Find("fluent-button").TextContent.Trim() == "Register a payment");
        var receipt = page.Find("a[download]");
        Assert.Equal("api/buildinghub/v1/buildings/sample-tower/billing/periods/9/receipt?language=en", receipt.GetAttribute("href"));
        Assert.Contains(page.FindAll("a"), a => a.GetAttribute("href") == "sample-tower/support/27");
    }

    [Fact]
    public async Task An_unpaid_building_is_read_only_except_payments_and_tickets_r0026_ac2()
    {
        await SignInAsync(2, Role.Manager);
        await NoticeAsync(Role.Manager, new SubscriptionNotice(SubscriptionState.Unpaid, new DateOnly(2026, 12, 12), null));
        var session = Services.GetRequiredService<SessionState>();
        Api.Json($"GET {Subscription}", Response() with { Status = new SubscriptionStatusItem(SubscriptionState.Unpaid, null, new DateOnly(2026, 12, 4), new DateOnly(2026, 12, 4), new DateOnly(2026, 12, 11), null) });

        Assert.False(session.CanChange(Role.Manager));
        Assert.True(session.CanChangeWhenUnpaid(Role.Manager));
        var page = Render<SubscriptionPage>();
        page.WaitForAssertion(() => Assert.Contains("Register a payment", page.Markup, StringComparison.Ordinal));
        var banner = Render<BuildingBanner>();
        Assert.Contains("You can still register the payment and open tickets.", banner.Markup, StringComparison.Ordinal);
        Assert.Contains("href=\"sample-tower/subscription\"", banner.Markup, StringComparison.Ordinal);
        var tickets = Render<NewTicketPage>();
        Assert.False(tickets.FindComponents<FluentButton>().Single(b => b.Find("fluent-button").TextContent.Trim() == "Send").Instance.Disabled);
    }

    [Fact]
    public async Task A_resident_of_an_unpaid_building_is_told_to_ask_the_manager_r0026_ac1()
    {
        await SignInAsync(4, Role.Resident);
        await NoticeAsync(Role.Resident, new SubscriptionNotice(SubscriptionState.Unpaid, new DateOnly(2026, 12, 12), null));

        var banner = Render<BuildingBanner>();

        Assert.Contains("Contact your building's manager.", banner.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("sample-tower/subscription", banner.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_manager_is_warned_in_grace_with_the_deadline()
    {
        await SignInAsync(2, Role.Manager);
        await NoticeAsync(Role.Manager, new SubscriptionNotice(SubscriptionState.Grace, new DateOnly(2026, 12, 24), 4));

        var banner = Render<BuildingBanner>();

        Assert.Contains("(4 days left); after that the building becomes read-only", banner.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_administrator_accepts_a_claim_and_a_rejection_needs_a_reason_r0026_fr5()
    {
        await SignInAsync(1, Role.Administrator);
        Api.Json("GET platform/billing/claims", new PagedList<SubscriptionClaimItem>([Claim()], 1, 50, 1))
           .Json("GET platform/billing/settings", new BillingSettingsResponse(true, 30, 7, null, MonthBasis.Jalali, [], [], null))
           .Json("POST platform/billing/claims/5/accept", Claim(ClaimState.Accepted, 9))
           .Json("POST platform/billing/claims/5/reject", Claim(ClaimState.Rejected));
        var page = Render<BillingPage>();
        page.WaitForAssertion(() => Assert.Contains("123456789012", page.Markup, StringComparison.Ordinal));
        Assert.Contains("state=open", Api.Requests.First(r => r.Path.StartsWith("platform/billing/claims", StringComparison.Ordinal)).Path, StringComparison.Ordinal);

        await ClickAsync(page, "Reject");
        Assert.Contains("200,000 rials less than the fee", page.Markup, StringComparison.Ordinal);
        await ClickAsync(page, "Reject");
        Assert.Empty(Api.Posts("platform/billing/claims/5/reject"));
        await TypeAreaAsync(page, "Reason", "The amount is short.");
        await ClickAsync(page, "Reject");
        Assert.Contains("\"message\":\"The amount is short.\"", Api.Posts("platform/billing/claims/5/reject").Single().Body, StringComparison.Ordinal);

        await ClickAsync(page, "Accept payment");
        await ClickAsync(page, "Accept payment");
        Assert.Contains("\"message\":null", Api.Posts("platform/billing/claims/5/accept").Single().Body, StringComparison.Ordinal);
        Assert.Contains("The payment of Sample Tower was accepted.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Settings_and_prices_are_saved_with_an_empty_free_limit_off_r0026_fr1_to_fr3()
    {
        await SignInAsync(1, Role.Administrator);
        var settings = new BillingSettingsResponse(false, 30, 7, 6, MonthBasis.Jalali,
            [new SubscriptionPriceItem(PeriodKind.Monthly, 100_000, true, new DateOnly(2026, 1, 1))], [], null);
        Api.Json("GET platform/billing/claims", new PagedList<SubscriptionClaimItem>([], 1, 50, 0))
           .Json("GET platform/billing/settings", settings)
           .Json("POST platform/billing/settings", settings with { FreeBelowApartments = null, TrialDays = 45 })
           .Json("POST platform/billing/prices", settings);
        var page = Render<BillingPage>();
        page.WaitForAssertion(() => Assert.Contains("Months counted in", page.Markup, StringComparison.Ordinal));

        await TypeAsync(page, "Trial (days)", "۴۵");
        await TypeAsync(page, "Free below (active apartments)", "");
        await TypeAsync(page, "IBAN", "IR22 0000 0000 0000 0000 0000 01");
        await TypeAsync(page, "Account holder", "Sample Operator");
        await ClickAsync(page, "Save");
        var body = Api.Posts("platform/billing/settings").Single().Body;
        Assert.Contains("\"trialDays\":45", body, StringComparison.Ordinal);
        Assert.Contains("\"freeBelowApartments\":null", body, StringComparison.Ordinal);
        Assert.Contains("\"depositIban\":\"IR22 0000 0000 0000 0000 0000 01\"", body, StringComparison.Ordinal);
        Assert.Contains("\"depositAccountHolder\":\"Sample Operator\"", body, StringComparison.Ordinal);

        await page.InvokeAsync(() => page.FindAll("button.link-button")[1].Click());
        await AmountAsync(page, "Price per apartment per month (rials)", "95,000");
        await ClickAsync(page, "Save");
        var price = Api.Posts("platform/billing/prices").Single().Body;
        Assert.Contains("\"kind\":\"Quarterly\"", price, StringComparison.Ordinal);
        Assert.Contains("\"pricePerApartmentMonth\":95000", price, StringComparison.Ordinal);
        Assert.Contains("The Quarterly price was saved.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task One_building_is_freed_and_its_trial_extended_r0026_fr2_fr3()
    {
        await SignInAsync(1, Role.Administrator);
        var subscription = new BuildingSubscriptionResponse(1, "sample-tower", "Sample Tower", null, 24, Trial, [], []);
        Api.Json("GET platform/billing/buildings/1", subscription)
           .Json("POST platform/billing/buildings/1/requirement", subscription with { Required = false, Status = Trial with { State = SubscriptionState.NotRequired } })
           .Json("POST platform/billing/buildings/1/trial", subscription);
        var card = Render<BuildingSubscriptionCard>(p => p.Add(x => x.BuildingId, 1L));
        card.WaitForAssertion(() => Assert.Contains("Active apartments", card.Markup, StringComparison.Ordinal));

        await ChooseAsync(card, "Subscription", "free");
        await ClickAsync(card, "Save");
        Assert.Contains("\"required\":false", Api.Posts("platform/billing/buildings/1/requirement").Single().Body, StringComparison.Ordinal);
        Assert.Contains("Not required", card.Markup, StringComparison.Ordinal);

        await ClickAsync(card, "Set trial end");
        Assert.Contains("\"trialEndsOn\":\"2027-01-02\"", Api.Posts("platform/billing/buildings/1/trial").Single().Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_subscription_ticket_on_the_desk_offers_the_claims_decision()
    {
        await SignInAsync(1, Role.Administrator);
        var summary = new TicketSummary(27, 1, "sample-tower", "Sample Tower", TicketCategory.Subscription, "Quarterly payment", TicketState.Open, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, true);
        Api.Json("GET platform/tickets/27", new TicketDetails(summary, "Maryam Sample", null, false, null, null, null, null, [], Claim()));

        var page = Render<DeskTicketPage>(p => p.Add(x => x.Id, 27L));

        page.WaitForAssertion(() => Assert.Contains("Accept payment", page.Markup, StringComparison.Ordinal));
        Assert.Contains("7,200,000 rials", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Ask for more information", page.Markup, StringComparison.Ordinal);
    }
}
