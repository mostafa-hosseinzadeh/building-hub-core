using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.Support;
using BuildingHub.Web.Client.Components;
using BuildingHub.Web.Client.Features.Support;
using BuildingHub.Web.Client.Layout;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;

namespace BuildingHub.Web.Client.Tests.Pages;

/// <summary>Tickets and feedback (R-0024 FR-1 to FR-5, FR-7, AC-1, AC-3; prototypes/m1t/tickets.html,
/// admin-tickets.html, feedback.html). Synthetic data only.</summary>
public sealed class SupportPagesTests() : ClientTestContext("en")
{
    private const string Tickets = "buildings/sample-tower/support/tickets";

    private static readonly DateTimeOffset Now = new(2026, 12, 19, 8, 30, 0, TimeSpan.Zero);

    private static readonly TicketSummary Bug =
        new(24, 1, "sample-tower", "Sample Tower", TicketCategory.Bug, "Lift charge shown twice", TicketState.WaitingForManager, Now, Now, null, true);

    private static TicketDetails Details(TicketSummary ticket, bool canReopen = false, RouteChangeData? route = null, ManualVerificationData? manual = null, TicketDecision? decision = null) =>
        new(ticket, "Maryam Sample", ticket.State is TicketState.Resolved or TicketState.Closed ? Now : null, canReopen, decision, decision is null ? null : Now, route, manual,
        [
            new TicketMessageItem(1, false, "Maryam Sample", "The December bill of unit 7 shows the lift twice.", Now, []),
            new TicketMessageItem(2, true, "Sample Operator", "Which month exactly?", Now, []),
        ]);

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

    private string Uri => Services.GetRequiredService<NavigationManager>().Uri;

    [Fact]
    public async Task The_manager_sees_every_ticket_by_last_activity_with_unread_ones_marked()
    {
        await SignInAsync(2, Role.Manager);
        Api.Json($"GET {Tickets}", new PagedList<TicketSummary>([Bug, Bug with { Id = 21, Subject = "Autumn quarter", State = TicketState.Resolved, Unread = false }], 1, 50, 2));

        var page = Render<TicketsPage>();

        page.WaitForAssertion(() => Assert.Contains("Lift charge shown twice", page.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("state=", Api.Requests.Single(r => r.Path.StartsWith(Tickets, StringComparison.Ordinal)).Path, StringComparison.Ordinal);
        var rows = page.FindAll("tbody tr");
        Assert.Contains("unread", rows[0].ClassName, StringComparison.Ordinal);
        Assert.Contains("Waiting for you", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("Resolved", rows[1].TextContent, StringComparison.Ordinal);

        await ChooseAsync(page, "Status", "active");
        Assert.Contains("state=active", Api.Requests.Last(r => r.Path.StartsWith(Tickets, StringComparison.Ordinal)).Path, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tickets_are_the_managers_only()
    {
        await SignInAsync(3, Role.Auditor);

        var page = Render<TicketsPage>();

        Assert.Contains("Not available to you", page.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain(Api.Requests, r => r.Path.Contains("support", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_route_change_ticket_sends_the_new_route_and_opens_the_ticket()
    {
        await SignInAsync(2, Role.Manager);
        var opened = Bug with { Id = 25, Category = TicketCategory.RouteChange, Subject = "Two blocks", State = TicketState.Open };
        Api.Json($"POST {Tickets}", Details(opened));
        var page = Render<NewTicketPage>();

        await ChooseAsync(page, "Kind", TicketCategory.RouteChange);
        await ClickAsync(page, "Send");
        Assert.Contains("Required.", page.Markup, StringComparison.Ordinal);
        Assert.Empty(Api.Posts(Tickets));

        await TypeAsync(page, "New address", " Sample-Tower-North ");
        await TypeAsync(page, "Subject", "Two blocks");
        await TypeAreaAsync(page, "Message", "The building now has two blocks.");
        await ClickAsync(page, "Send");

        var body = Api.Posts(Tickets).Single().Body;
        Assert.Contains("\"category\":\"RouteChange\"", body, StringComparison.Ordinal);
        Assert.Contains("\"route\":\"sample-tower-north\"", body, StringComparison.Ordinal);
        Assert.Contains("\"partyId\":null", body, StringComparison.Ordinal);
        Assert.EndsWith("sample-tower/support/25", Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_taken_route_is_shown_on_its_field()
    {
        await SignInAsync(2, Role.Manager);
        Api.Problem($"POST {Tickets}", HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest, ("route", "tenancy.route_taken"));
        var page = Render<NewTicketPage>();
        await ChooseAsync(page, "Kind", TicketCategory.RouteChange);
        await TypeAsync(page, "New address", "sample-tower-north");
        await TypeAsync(page, "Subject", "Two blocks");
        await TypeAreaAsync(page, "Message", "Please.");

        await ClickAsync(page, "Send");

        var field = page.FindComponents<TextField>().Single(f => f.Instance.Label == "New address");
        Assert.NotNull(field.Instance.Error);
    }

    [Fact]
    public async Task A_manual_verification_is_opened_from_the_persons_page_with_their_record()
    {
        await SignInAsync(2, Role.Manager);
        Api.Json("GET buildings/sample-tower/people/parties/21", new PartySummary(21, PartyKind.Real, "Nasrin", "Farzi", null, "Nasrin Farzi", "+989120000140", null, null, false, false))
           .Json($"POST {Tickets}", Details(Bug with { Id = 26, Category = TicketCategory.ManualVerification }));
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("sample-tower/support/new?category=ManualVerification&party=21");

        var page = Render<NewTicketPage>();

        page.WaitForAssertion(() => Assert.Contains("+989120000140", page.Markup, StringComparison.Ordinal));
        Assert.Equal("Manual verification for Nasrin Farzi", page.FindComponents<TextField>().Single(f => f.Instance.Label == "Subject").Instance.Value);
        await TypeAreaAsync(page, "Message", "She is 78 and has no messenger.");
        await ClickAsync(page, "Send");
        var body = Api.Posts(Tickets).Single().Body;
        Assert.Contains("\"category\":\"ManualVerification\"", body, StringComparison.Ordinal);
        Assert.Contains("\"partyId\":21", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_manual_verification_without_a_record_points_to_the_people_page()
    {
        await SignInAsync(2, Role.Manager);
        var page = Render<NewTicketPage>();

        await ChooseAsync(page, "Kind", TicketCategory.ManualVerification);

        Assert.Contains("Open this ticket from the person's page", page.Markup, StringComparison.Ordinal);
        Assert.True(page.FindComponents<FluentButton>().Single(b => b.Find("fluent-button").TextContent.Trim() == "Send").Instance.Disabled);
    }

    [Fact]
    public async Task The_manager_replies_and_the_thread_shows_both_sides()
    {
        await SignInAsync(2, Role.Manager);
        Api.Json($"GET {Tickets}/24", Details(Bug))
           .Json($"POST {Tickets}/24/messages", Details(Bug with { State = TicketState.WaitingForAdministrator, Unread = false }));
        var page = Render<TicketPage>(p => p.Add(x => x.Id, 24L));
        page.WaitForAssertion(() => Assert.Contains("Ticket 24: <bdi>Lift charge shown twice</bdi>", page.Markup, StringComparison.Ordinal));
        Assert.Contains("Sample Operator (administrator)", page.Find("li.from-admin").TextContent, StringComparison.Ordinal);

        await ClickAsync(page, "Send reply");
        Assert.Empty(Api.Posts($"{Tickets}/24/messages"));
        await TypeAreaAsync(page, "Message", "December 1405.");
        await ClickAsync(page, "Send reply");

        Assert.Contains("\"message\":\"December 1405.\"", Api.Posts($"{Tickets}/24/messages").Single().Body, StringComparison.Ordinal);
        Assert.Contains("Your reply was sent.", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Waiting for the administrator", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_closed_ticket_reopens_within_14_days_and_not_after()
    {
        await SignInAsync(2, Role.Manager);
        var closed = Bug with { State = TicketState.Closed, Unread = false };
        Api.Json($"GET {Tickets}/24", Details(closed, canReopen: true))
           .Json($"POST {Tickets}/24/reopen", Details(Bug with { State = TicketState.WaitingForAdministrator }));
        var page = Render<TicketPage>(p => p.Add(x => x.Id, 24L));
        page.WaitForAssertion(() => Assert.Contains("Reopen", page.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Close ticket", page.Markup, StringComparison.Ordinal);

        await ClickAsync(page, "Reopen");
        Assert.Contains("\"message\":null", Api.Posts($"{Tickets}/24/reopen").Single().Body, StringComparison.Ordinal);
        Assert.Contains("The ticket is open again.", page.Markup, StringComparison.Ordinal);

        Api.Json($"GET {Tickets}/24", Details(closed, canReopen: false));
        var late = Render<TicketPage>(p => p.Add(x => x.Id, 24L));
        late.WaitForAssertion(() => Assert.Contains("More than 14 days have passed", late.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Closing_asks_first()
    {
        await SignInAsync(2, Role.Manager);
        JSInterop.Setup<bool>("confirm", _ => true).SetResult(true);
        Api.Json($"GET {Tickets}/24", Details(Bug))
           .Json($"POST {Tickets}/24/close", Details(Bug with { State = TicketState.Closed }, canReopen: true));
        var page = Render<TicketPage>(p => p.Add(x => x.Id, 24L));
        page.WaitForAssertion(() => Assert.Contains("Close ticket", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Close ticket");

        Assert.Single(Api.Posts($"{Tickets}/24/close"));
        Assert.Contains("The ticket is closed.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_desk_shows_the_oldest_wait_and_filters_one_building_r0024_fr4()
    {
        await SignInAsync(1, Role.Administrator);
        var waiting = Bug with { State = TicketState.WaitingForAdministrator, WaitingSince = Now };
        Api.Json("GET platform/tickets", new TicketList([waiting], 1, 50, 1, Now));
        Services.GetRequiredService<NavigationManager>().NavigateTo("platform/tickets?building=1");

        var page = Render<TicketDeskPage>();

        page.WaitForAssertion(() => Assert.Contains("The oldest unanswered ticket has waited since", page.Markup, StringComparison.Ordinal));
        var first = Api.Requests.First(r => r.Path.StartsWith("platform/tickets", StringComparison.Ordinal)).Path;
        Assert.Contains("state=unanswered", first, StringComparison.Ordinal);
        Assert.Contains("buildingId=1", first, StringComparison.Ordinal);
        Assert.Contains("Waiting for you", page.Find("tbody tr").TextContent, StringComparison.Ordinal);

        await ChooseAsync(page, "Kind", nameof(TicketCategory.RouteChange));
        Assert.Contains("category=RouteChange", Api.Requests.Last(r => r.Path.StartsWith("platform/tickets", StringComparison.Ordinal)).Path, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Approving_a_route_change_changes_the_route_from_the_ticket_r0024_ac1()
    {
        await SignInAsync(1, Role.Administrator);
        var ticket = Bug with { Id = 25, Category = TicketCategory.RouteChange, State = TicketState.WaitingForAdministrator };
        var route = new RouteChangeData("sample-tower", "sample-tower-north", true, null);
        Api.Json("GET platform/tickets/25", Details(ticket, route: route))
           .Json("POST platform/tickets/25/decision", Details(ticket with { State = TicketState.Resolved }, route: route with { CurrentRoute = "sample-tower-north" }, decision: TicketDecision.Approved));
        var page = Render<DeskTicketPage>(p => p.Add(x => x.Id, 25L));
        page.WaitForAssertion(() => Assert.Contains("Free and valid", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Approve and change the address");
        await ClickAsync(page, "Approve and change the address");

        Assert.Contains("\"decision\":\"Approved\"", Api.Posts("platform/tickets/25/decision").Single().Body, StringComparison.Ordinal);
        Assert.Contains("The address change was approved on", page.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Send answer", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_route_no_longer_free_cannot_be_approved_but_can_be_refused_with_a_reason()
    {
        await SignInAsync(1, Role.Administrator);
        var ticket = Bug with { Id = 25, Category = TicketCategory.RouteChange, State = TicketState.WaitingForAdministrator };
        Api.Json("GET platform/tickets/25", Details(ticket, route: new RouteChangeData("sample-tower", "sample-tower-north", false, "tenancy.route_taken")))
           .Json("POST platform/tickets/25/decision", Details(ticket with { State = TicketState.Resolved }, decision: TicketDecision.Refused));
        var page = Render<DeskTicketPage>(p => p.Add(x => x.Id, 25L));
        page.WaitForAssertion(() => Assert.Contains("Another building already uses this address.", page.Markup, StringComparison.Ordinal));
        Assert.True(page.FindComponents<FluentButton>().Single(b => b.Find("fluent-button").TextContent.Trim() == "Approve and change the address").Instance.Disabled);

        await ClickAsync(page, "Refuse");
        await ClickAsync(page, "Refuse");
        Assert.Empty(Api.Posts("platform/tickets/25/decision"));
        await TypeAreaAsync(page, "Reason", "Choose another address.");
        await ClickAsync(page, "Refuse");

        var body = Api.Posts("platform/tickets/25/decision").Single().Body;
        Assert.Contains("\"decision\":\"Refused\"", body, StringComparison.Ordinal);
        Assert.Contains("\"message\":\"Choose another address.\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_manual_verification_needs_how_the_number_was_checked()
    {
        await SignInAsync(1, Role.Administrator);
        var ticket = Bug with { Id = 26, Category = TicketCategory.ManualVerification, State = TicketState.Open };
        var manual = new ManualVerificationData(21, "Nasrin Farzi", "+989120000140", false, null);
        Api.Json("GET platform/tickets/26", Details(ticket, manual: manual))
           .Json("POST platform/tickets/26/decision", Details(ticket with { State = TicketState.Resolved }, manual: manual with { VerifiedPersonId = 9 }, decision: TicketDecision.Approved));
        var page = Render<DeskTicketPage>(p => p.Add(x => x.Id, 26L));
        page.WaitForAssertion(() => Assert.Contains("+989120000140", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Verify the number");
        await ClickAsync(page, "Verify the number");
        Assert.Empty(Api.Posts("platform/tickets/26/decision"));
        await TypeAreaAsync(page, "How did you check the number?", "Called the number; she read back the code.");
        await ClickAsync(page, "Verify the number");

        Assert.Contains("\"message\":\"Called the number; she read back the code.\"", Api.Posts("platform/tickets/26/decision").Single().Body, StringComparison.Ordinal);
        Assert.Contains("The number was verified by hand on", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_administrator_answers_and_resolves()
    {
        await SignInAsync(1, Role.Administrator);
        var ticket = Bug with { State = TicketState.WaitingForAdministrator };
        Api.Json("GET platform/tickets/24", Details(ticket))
           .Json("POST platform/tickets/24/resolve", Details(ticket with { State = TicketState.Resolved }));
        var page = Render<DeskTicketPage>(p => p.Add(x => x.Id, 24L));
        page.WaitForAssertion(() => Assert.Contains("Send answer", page.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Decision", page.Markup, StringComparison.Ordinal);

        await TypeAreaAsync(page, "Message", "Fixed in the next version.");
        await ClickAsync(page, "Resolve");

        Assert.Contains("\"message\":\"Fixed in the next version.\"", Api.Posts("platform/tickets/24/resolve").Single().Body, StringComparison.Ordinal);
        Assert.Contains("The ticket is resolved.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Feedback_names_the_page_it_came_from_and_lists_the_senders_own_r0024_ac3()
    {
        await SignInAsync(4, Role.Resident);
        Api.Json("GET access/feedback", new[] { new FeedbackItem(3, FeedbackKind.Problem, "Dates are cut on the phone.", null, Now, "Fixed in 1.2.", Now, true) })
           .Json("POST access/feedback", new FeedbackItem(4, FeedbackKind.Idea, "Bills in the Bale bot too.", "/sample-tower/my-home", Now, null, null, false));
        Services.GetRequiredService<NavigationManager>().NavigateTo("account/feedback?from=%2Fsample-tower%2Fmy-home");

        var page = Render<FeedbackPage>();

        page.WaitForAssertion(() => Assert.Contains("Fixed in 1.2.", page.Markup, StringComparison.Ordinal));
        Assert.Contains("New reply", page.Markup, StringComparison.Ordinal);
        Assert.Contains("<span class=\"ltr\">/sample-tower/my-home</span>", page.Markup, StringComparison.Ordinal);
        await TypeAreaAsync(page, "Message", "Bills in the Bale bot too.");
        await ClickAsync(page, "Send");

        var body = Api.Posts("access/feedback").Single().Body;
        Assert.Contains("\"kind\":\"Idea\"", body, StringComparison.Ordinal);
        Assert.Contains("\"page\":\"/sample-tower/my-home\"", body, StringComparison.Ordinal);
        Assert.Contains("Your feedback was sent.", page.Markup, StringComparison.Ordinal);
        Assert.Equal(2, page.FindAll("ol.thread > li").Count);
    }

    [Fact]
    public async Task Feedback_keeps_only_an_address_inside_the_app()
    {
        await SignInAsync(4, Role.Resident);
        Api.Json("GET access/feedback", Array.Empty<FeedbackItem>());
        Services.GetRequiredService<NavigationManager>().NavigateTo("account/feedback?from=https%3A%2F%2Fexample.org");

        var page = Render<FeedbackPage>();

        page.WaitForAssertion(() => Assert.Contains("You have not sent any feedback yet.", page.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("example.org", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_administrator_replies_to_feedback_once()
    {
        await SignInAsync(1, Role.Administrator);
        var item = new FeedbackAdminItem(3, FeedbackKind.Idea, "Bills in the Bale bot too.", "/my-home", Now, 4, "Zahra Sample", null, null);
        Api.Json("GET platform/feedback", new PagedList<FeedbackAdminItem>([item], 1, 50, 1))
           .Json("POST platform/feedback/3/reply", item with { Reply = "Planned for M5.", RepliedAt = Now });
        var page = Render<FeedbackDeskPage>();
        page.WaitForAssertion(() => Assert.Contains("Zahra Sample", page.Markup, StringComparison.Ordinal));
        Assert.Contains("answered=false", Api.Requests.First(r => r.Path.StartsWith("platform/feedback", StringComparison.Ordinal)).Path, StringComparison.Ordinal);

        await page.InvokeAsync(() => page.Find("button.link-button").Click());
        await TypeAreaAsync(page, "Reply", "Planned for M5.");
        await ClickAsync(page, "Send reply");

        Assert.Contains("\"reply\":\"Planned for M5.\"", Api.Posts("platform/feedback/3/reply").Single().Body, StringComparison.Ordinal);
        Assert.Contains("Your reply to Zahra Sample was sent.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_menu_shows_what_waits_and_feedback_carries_the_page_r0024_fr7()
    {
        await SignInAsync(2, Role.Manager);
        Api.Json("GET access/support/summary", new SupportSummary(2, 1, null, null));
        Services.GetRequiredService<NavigationManager>().NavigateTo("sample-tower/people");

        var menu = Render<NavMenu>();

        menu.WaitForAssertion(() => Assert.Contains("2 new", menu.Find("a[href='sample-tower/support']").TextContent, StringComparison.Ordinal));
        var feedback = menu.Find("a[href^='account/feedback']");
        Assert.Equal("account/feedback?from=%2Fsample-tower%2Fpeople", feedback.GetAttribute("href"));
        Assert.Contains("1 new", feedback.TextContent, StringComparison.Ordinal);
    }
}
