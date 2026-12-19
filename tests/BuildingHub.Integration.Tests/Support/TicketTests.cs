using System.Collections.Concurrent;
using System.Net;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Support;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Domain.Identity;
using BuildingHub.Domain.Messaging;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using BuildingHub.Integration.Tests.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingHub.Integration.Tests.Support;

/// <summary>Email notices as the app would queue them, kept for the assertions (R-0024 FR-7).</summary>
internal sealed class RecordingEmailNotices : IEmailNotices
{
    public ConcurrentQueue<(long UserId, string Subject, string Body)> Sent { get; } = new();

    public Task QueueAsync(IReadOnlyCollection<long> userIds, Func<bool, (string Subject, string Body)> text, CancellationToken cancellationToken)
    {
        var (subject, body) = text(false);
        foreach (var id in userIds)
        {
            Sent.Enqueue((id, subject, body));
        }

        return Task.CompletedTask;
    }
}

/// <summary>Managers' tickets to the administrator (R-0024 FR-1 to FR-4, FR-7, AC-1): typed tickets whose action is
/// taken in the ticket, the thread and its states, the administrator's view of every building, and notices. Runs on
/// both engines. Synthetic data only.</summary>
public sealed class TicketTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Tickets = "buildings/sample-tower/support/tickets";

    private readonly RecordingEmailNotices _emails = new();
    private AppHost _host = null!;
    private SampleSetup _setup = null!;
    private ApiClient _admin = null!;
    private ApiClient _manager = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database, services: s => s.AddSingleton<IEmailNotices>(_emails));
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
    [Trait("AC", "R-0024.AC-1")]
    public async Task An_approved_route_change_changes_the_route_keeps_the_old_one_redirecting_and_resolves_the_ticket()
    {
        var opened = await _manager.PostOkAsync<TicketDetails>(Tickets, new OpenTicketRequest(TicketCategory.RouteChange, "Route for the north block", "The building became two blocks.", "North-Tower", null));
        Assert.Equal(TicketState.Open, opened.Ticket.State);
        Assert.Equal(new RouteChangeData(SetupData.Route, "north-tower", true, null), opened.RouteChange);

        var desk = await _admin.GetOkAsync<TicketList>("platform/tickets?state=unanswered");
        Assert.Equal(opened.Ticket.Id, Assert.Single(desk.Items).Id);
        Assert.Equal(desk.Items[0].OpenedAt, desk.OldestUnansweredSince);
        Assert.True(desk.Items[0].Unread);

        var decided = await _admin.PostOkAsync<TicketDetails>($"platform/tickets/{opened.Ticket.Id}/decision", new TicketDecisionRequest(TicketDecision.Approved, "The new route is set."));

        Assert.Equal(TicketState.Resolved, decided.Ticket.State);
        Assert.Equal(TicketDecision.Approved, decided.Decision);
        Assert.Equal("north-tower", decided.Ticket.BuildingRoute);
        var building = await _admin.GetOkAsync<PlatformBuildingDetails>($"platform/buildings/{_setup.BuildingId}");
        Assert.Equal(["north-tower", SetupData.Route], building.Routes.Select(r => r.Route));
        Assert.Null(building.Routes[1].RedirectRemovedAt);
        using (var anonymous = _host.CreateClient(followRedirects: false))
        {
            using var old = await anonymous.GetAsync("buildings/sample-tower/access/session");
            Assert.Equal(HttpStatusCode.PermanentRedirect, old.StatusCode);
            Assert.Equal("/api/buildinghub/v1/buildings/north-tower/access/session", old.Headers.Location!.OriginalString);
        }

        // The route change, its redirect and the ticket are audited in the building's own chain.
        var audit = await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters()
            .Where(e => e.TenantId == _setup.BuildingId && (e.Action.StartsWith("support.") || e.Action == "tenancy.route_changed"))
            .OrderBy(e => e.Id).Select(e => e.Action).ToListAsync());
        Assert.Equal(["support.ticket_opened", "tenancy.route_changed", "support.ticket_approved"], audit);

        Assert.False(decided.Ticket.Unread);
        Assert.True(Assert.Single((await _manager.GetOkAsync<Contracts.Common.PagedList<TicketSummary>>("buildings/north-tower/support/tickets")).Items).Unread);
        var mine = await _manager.GetOkAsync<TicketDetails>($"buildings/north-tower/support/tickets/{opened.Ticket.Id}");
        Assert.Equal(["The building became two blocks.", "The new route is set."], mine.Messages.Select(m => m.Body));
        Assert.Equal([false, true], mine.Messages.Select(m => m.ByAdministrator));
    }

    [Fact]
    public async Task A_route_change_asks_for_a_valid_free_route_and_is_checked_again_when_approved()
    {
        foreach (var (route, code) in new[] { ("admin", "tenancy.route_reserved"), (SetupData.Route, "tenancy.route_unchanged"), ("", "validation.required") })
        {
            using var invalid = await _manager.PostAsync(Tickets, new OpenTicketRequest(TicketCategory.RouteChange, "New route", "Please.", route, null));
            var problem = await ApiClient.AssertProblemAsync(invalid, HttpStatusCode.BadRequest, "validation.invalid_request");
            Assert.Contains(code, problem.GetRawText(), StringComparison.Ordinal);
        }

        var opened = await _manager.PostOkAsync<TicketDetails>(Tickets, new OpenTicketRequest(TicketCategory.RouteChange, "New route", "Please.", "north-tower", null));
        await SetupData.CreateBuildingAsync(_host, _setup.ManagerUserId, SetupData.Building(route: "north-tower", name: "North Tower"));

        var details = await _admin.GetOkAsync<TicketDetails>($"platform/tickets/{opened.Ticket.Id}");
        Assert.Equal(new RouteChangeData(SetupData.Route, "north-tower", false, "tenancy.route_taken"), details.RouteChange);
        using var approve = await _admin.PostAsync($"platform/tickets/{opened.Ticket.Id}/decision", new TicketDecisionRequest(TicketDecision.Approved, null));
        Assert.Contains("tenancy.route_taken", (await ApiClient.AssertProblemAsync(approve, HttpStatusCode.BadRequest, "validation.invalid_request")).GetRawText(), StringComparison.Ordinal);

        using var bare = await _admin.PostAsync($"platform/tickets/{opened.Ticket.Id}/decision", new TicketDecisionRequest(TicketDecision.Refused, null));
        Assert.Contains("message", (await ApiClient.AssertProblemAsync(bare, HttpStatusCode.BadRequest, "validation.invalid_request")).GetRawText(), StringComparison.Ordinal);
        var refused = await _admin.PostOkAsync<TicketDetails>($"platform/tickets/{opened.Ticket.Id}/decision", new TicketDecisionRequest(TicketDecision.Refused, "That route is taken now; choose another."));
        Assert.Equal((TicketState.Resolved, TicketDecision.Refused), (refused.Ticket.State, refused.Decision));
        Assert.Equal(SetupData.Route, (await _admin.GetOkAsync<PlatformBuildingDetails>($"platform/buildings/{_setup.BuildingId}")).Routes[0].Route);

        var plain = await _manager.PostOkAsync<TicketDetails>(Tickets, new OpenTicketRequest(TicketCategory.Subscription, "Autumn quarter", "Paid on 1405/07/01.", "ignored-route", 99));
        Assert.Null(plain.RouteChange);
        using var notTyped = await _admin.PostAsync($"platform/tickets/{plain.Ticket.Id}/decision", new TicketDecisionRequest(TicketDecision.Approved, null));
        await ApiClient.AssertProblemAsync(notTyped, HttpStatusCode.Conflict, "support.action_not_available");
    }

    [Fact]
    public async Task An_approved_manual_verification_creates_the_verified_person_with_the_message_as_reason()
    {
        var party = await PeopleData.PersonAsync(_manager, "Nasrin Sample", "0912 000 0140");
        var withoutMobile = await PeopleData.PersonAsync(_manager, "Sample Nobody");
        using (var noMobile = await _manager.PostAsync(Tickets, new OpenTicketRequest(TicketCategory.ManualVerification, "Verify", "No messenger.", null, withoutMobile)))
        {
            await ApiClient.AssertProblemAsync(noMobile, HttpStatusCode.Conflict, "tenancy.not_invitable");
        }

        var opened = await _manager.PostOkAsync<TicketDetails>(Tickets, new OpenTicketRequest(TicketCategory.ManualVerification, "Owner of unit 12 has no messenger", "She is 78 and uses no messenger.", null, party));
        Assert.Equal(new ManualVerificationData(party, "Nasrin Sample", "+989120000140", false, null), opened.ManualVerification);

        using (var noReason = await _admin.PostAsync($"platform/tickets/{opened.Ticket.Id}/decision", new TicketDecisionRequest(TicketDecision.Approved, " ")))
        {
            Assert.Contains("message", (await ApiClient.AssertProblemAsync(noReason, HttpStatusCode.BadRequest, "validation.invalid_request")).GetRawText(), StringComparison.Ordinal);
        }

        var approved = await _admin.PostOkAsync<TicketDetails>($"platform/tickets/{opened.Ticket.Id}/decision", new TicketDecisionRequest(TicketDecision.Approved, "Called the number; she read back the code."));

        Assert.Equal(TicketState.Resolved, approved.Ticket.State);
        Assert.NotNull(approved.ManualVerification!.VerifiedPersonId);
        var person = await _host.WithDbAsync(db => db.VerifiedPersons.SingleAsync(p => p.Mobile == "+989120000140"));
        Assert.Equal((Domain.Identity.VerificationMethod.Manual, approved.ManualVerification.VerifiedPersonId), (person.Method, (long?)person.Id));
        var audit = await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters()
            .Where(e => e.Action == "identity.verified_manually" || e.Action == "support.ticket_approved")
            .Select(e => new { e.Action, e.TenantId, e.Changes }).ToListAsync());
        Assert.Contains(audit, e => e.Action == "identity.verified_manually" && e.TenantId == null && e.Changes!.Contains("read back the code", StringComparison.Ordinal));
        Assert.Contains(audit, e => e.Action == "support.ticket_approved" && e.TenantId == _setup.BuildingId);

        using var again = await _manager.PostAsync(Tickets, new OpenTicketRequest(TicketCategory.ManualVerification, "Verify again", "Again.", null, party));
        await ApiClient.AssertProblemAsync(again, HttpStatusCode.Conflict, "identity.mobile_already_verified");
    }

    [Fact]
    public async Task Replies_pass_the_turn_and_the_manager_closes_and_reopens_within_14_days()
    {
        var opened = await _manager.PostOkAsync<TicketDetails>(Tickets, new OpenTicketRequest(TicketCategory.Bug, "Statement of unit 7", "The lift charge shows twice.", null, null));
        var id = opened.Ticket.Id;

        var answered = await _admin.PostOkAsync<TicketDetails>($"platform/tickets/{id}/messages", new TicketMessageRequest("Which month?"));
        Assert.Equal(TicketState.WaitingForManager, answered.Ticket.State);
        Assert.Null(answered.Ticket.WaitingSince);
        Assert.Equal(1, (await _manager.GetOkAsync<SupportSummary>("access/support/summary")).UnreadTickets);
        Assert.True(Assert.Single((await _manager.GetOkAsync<Contracts.Common.PagedList<TicketSummary>>(Tickets)).Items).Unread);

        Assert.Equal(2, (await _manager.GetOkAsync<TicketDetails>($"{Tickets}/{id}")).Messages.Count);
        Assert.Equal(0, (await _manager.GetOkAsync<SupportSummary>("access/support/summary")).UnreadTickets);

        _host.Clock.Advance(TimeSpan.FromHours(1));
        var replied = await _manager.PostOkAsync<TicketDetails>($"{Tickets}/{id}/messages", new TicketMessageRequest("Azar."));
        Assert.Equal(TicketState.WaitingForAdministrator, replied.Ticket.State);
        Assert.Equal(_host.Clock.GetUtcNow(), replied.Ticket.WaitingSince!.Value, TimeSpan.FromMilliseconds(1));
        Assert.Equal(1, (await _admin.GetOkAsync<SupportSummary>("access/support/summary")).AdministratorUnreadTickets);

        await _admin.PostOkAsync<TicketDetails>($"platform/tickets/{id}/resolve", null);
        using (var late = await _manager.PostAsync($"{Tickets}/{id}/messages", new TicketMessageRequest("One more thing.")))
        {
            await ApiClient.AssertProblemAsync(late, HttpStatusCode.Conflict, "support.ticket_not_open");
        }

        var reopened = await _manager.PostOkAsync<TicketDetails>($"{Tickets}/{id}/reopen", new TicketMessageRequest("It shows again in Dey."));
        Assert.Equal(TicketState.WaitingForAdministrator, reopened.Ticket.State);
        Assert.Equal(4, reopened.Messages.Count);

        var closed = await _manager.PostOkAsync<TicketDetails>($"{Tickets}/{id}/close", null);
        Assert.Equal(TicketState.Closed, closed.Ticket.State);
        Assert.True(closed.CanReopen);
        using (var adminLate = await _admin.PostAsync($"platform/tickets/{id}/messages", new TicketMessageRequest("Closed?")))
        {
            await ApiClient.AssertProblemAsync(adminLate, HttpStatusCode.Conflict, "support.ticket_not_open");
        }

        // The session does not last that long: the manager signs in again.
        _host.Clock.Advance(TimeSpan.FromDays(15));
        using var later = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
        Assert.False((await later.GetOkAsync<TicketDetails>($"{Tickets}/{id}")).CanReopen);
        using var tooLate = await later.PostAsync($"{Tickets}/{id}/reopen", null);
        await ApiClient.AssertProblemAsync(tooLate, HttpStatusCode.Conflict, "support.reopen_not_allowed");

        var actions = await _host.WithDbAsync(db => db.AuditEvents.Where(e => e.Action.StartsWith("support.")).OrderBy(e => e.Id).Select(e => e.Action).ToListAsync());
        Assert.Equal(["support.ticket_opened", "support.ticket_replied", "support.ticket_replied", "support.ticket_resolved", "support.ticket_reopened", "support.ticket_closed"], actions);
    }

    [Fact]
    public async Task The_administrator_sees_every_buildings_tickets_and_a_manager_only_their_own()
    {
        var otherManager = await SetupData.CreateAccountAsync(_host, new NewAccount("other", "Other Manager", StaffAccounts.NextPhone(), null, StaffAccounts.Password));
        var otherBuilding = await SetupData.CreateBuildingAsync(_host, otherManager, SetupData.Building(route: "other-tower", name: "Other Tower"));
        using var other = await StaffAccounts.SignInAsync(_host, "other", StaffAccounts.Password);
        var mine = await _manager.PostOkAsync<TicketDetails>(Tickets, new OpenTicketRequest(TicketCategory.Bug, "Ours", "Ours.", null, null));
        _host.Clock.Advance(TimeSpan.FromMinutes(5));
        var theirs = await other.PostOkAsync<TicketDetails>("buildings/other-tower/support/tickets", new OpenTicketRequest(TicketCategory.Other, "Theirs", "Theirs.", null, null));

        Assert.Equal([theirs.Ticket.Id], (await other.GetOkAsync<Contracts.Common.PagedList<TicketSummary>>("buildings/other-tower/support/tickets")).Items.Select(t => t.Id));
        using (var foreign = await other.GetAsync($"buildings/other-tower/support/tickets/{mine.Ticket.Id}"))
        {
            await ApiClient.AssertProblemAsync(foreign, HttpStatusCode.NotFound, "http.not_found");
        }

        using (var foreignReply = await other.PostAsync($"buildings/other-tower/support/tickets/{mine.Ticket.Id}/messages", new TicketMessageRequest("Hi")))
        {
            await ApiClient.AssertProblemAsync(foreignReply, HttpStatusCode.NotFound, "http.not_found");
        }

        var all = await _admin.GetOkAsync<TicketList>("platform/tickets");
        Assert.Equal([theirs.Ticket.Id, mine.Ticket.Id], all.Items.Select(t => t.Id));
        Assert.Equal(["Other Tower", "Sample Tower"], all.Items.Select(t => t.BuildingName));
        Assert.Equal(all.Items.Single(t => t.Id == mine.Ticket.Id).OpenedAt, all.OldestUnansweredSince);
        Assert.Equal([theirs.Ticket.Id], (await _admin.GetOkAsync<TicketList>($"platform/tickets?buildingId={otherBuilding}")).Items.Select(t => t.Id));
        Assert.Equal([mine.Ticket.Id], (await _admin.GetOkAsync<TicketList>("platform/tickets?category=bug")).Items.Select(t => t.Id));
        Assert.Empty((await _admin.GetOkAsync<TicketList>("platform/tickets?state=resolved")).Items);
        await ApiClient.AssertProblemAsync(await _admin.GetAsync("platform/tickets?state=3"), HttpStatusCode.BadRequest, "validation.invalid_request");
        await ApiClient.AssertProblemAsync(await _admin.GetAsync("platform/tickets?category=nonsense"), HttpStatusCode.BadRequest, "validation.invalid_request");

        // The administrator reads a building's pages, but answers tickets only at the desk; other roles have no tickets.
        using (var inBuilding = await _admin.PostAsync(Tickets, new OpenTicketRequest(TicketCategory.Bug, "x", "x", null, null)))
        {
            await ApiClient.AssertProblemAsync(inBuilding, HttpStatusCode.Forbidden, "tenancy.building_read_only");
        }

        await StaffAccounts.CreateAsync(_host, "auditor", Domain.Access.Role.Auditor);
        using var auditor = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await auditor.GetAsync(Tickets)).StatusCode);
        using var manager = await _manager.GetAsync("platform/tickets");
        Assert.Equal(HttpStatusCode.Forbidden, manager.StatusCode);
    }

    [Fact]
    public async Task Each_side_is_told_in_the_bot_and_by_email()
    {
        var chat = await LinkToBotAsync(_setup.ManagerUserId, 7_100_001);
        var opened = await _manager.PostOkAsync<TicketDetails>(Tickets, new OpenTicketRequest(TicketCategory.Bug, "Statement *bold*", "Text.", null, null));

        Assert.Contains(_emails.Sent, e => e.UserId == _setup.AdministratorUserId && e.Subject == $"BuildingHub: ticket {opened.Ticket.Id}" && e.Body.Contains("bug", StringComparison.Ordinal));
        Assert.DoesNotContain(_emails.Sent, e => e.UserId == _setup.ManagerUserId);

        await _admin.PostOkAsync<TicketDetails>($"platform/tickets/{opened.Ticket.Id}/messages", new TicketMessageRequest("Which month?"));

        Assert.Contains(_emails.Sent, e => e.UserId == _setup.ManagerUserId && e.Body.Contains("administrator replied", StringComparison.Ordinal));
        var notices = await _host.WithDbAsync(db => db.OutboundMessages.Where(m => m.ChatId == chat).Select(m => m.Text).ToListAsync());
        var notice = Assert.Single(notices);
        Assert.Contains(opened.Ticket.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), notice!, StringComparison.Ordinal);
        Assert.DoesNotContain("*bold*", notice!, StringComparison.Ordinal);
    }

    /// <summary>Gives the account a verified person linked to a chat of the platform bot; returns the chat.</summary>
    private Task<long> LinkToBotAsync(long userId, long chatId) => _host.WithDbAsync(async db =>
    {
        var phone = await db.Users.Where(u => u.Id == userId).Select(u => u.PhoneNumber).SingleAsync();
        var person = VerifiedPerson.Create(phone, "Sample", "Manager", _host.Clock.GetUtcNow()).Value;
        person.AttachAccount(userId);
        db.VerifiedPersons.Add(person);
        await db.SaveChangesAsync();
        db.MessengerAccounts.Add(MessengerAccount.Link(Domain.Platform.Messenger.Bale, chatId, chatId, person.Id, person.Mobile!, _host.Clock.GetUtcNow()));
        await db.SaveChangesAsync();
        return chatId;
    });
}
