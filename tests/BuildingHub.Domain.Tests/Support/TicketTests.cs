using BuildingHub.Domain.Common;
using BuildingHub.Domain.Support;

namespace BuildingHub.Domain.Tests.Support;

/// <summary>Ticket states and turns (R-0024 FR-2, FR-3) and feedback (FR-5).</summary>
public sealed class TicketTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_new_ticket_waits_for_the_administrator_and_turns_pass_between_the_sides()
    {
        var ticket = Ticket.Open(TicketCategory.Bug, "  Statement shows a charge twice ", 7, Now).Value;

        Assert.Equal("Statement shows a charge twice", ticket.Subject);
        Assert.Equal(TicketState.Open, ticket.State);
        Assert.Equal(Now, ticket.WaitingSince);
        Assert.True(ticket.UnreadByAdministrator);
        Assert.False(ticket.UnreadByManager);

        Assert.True(ticket.Reply(byAdministrator: true, Now.AddHours(1)).IsSuccess);
        Assert.Equal(TicketState.WaitingForManager, ticket.State);
        Assert.Null(ticket.WaitingSince);
        Assert.True(ticket.UnreadByManager);

        Assert.True(ticket.Reply(byAdministrator: false, Now.AddHours(2)).IsSuccess);
        Assert.Equal(TicketState.WaitingForAdministrator, ticket.State);
        Assert.Equal(Now.AddHours(2), ticket.WaitingSince);

        // A second message of the manager keeps the time the wait started.
        Assert.True(ticket.Reply(byAdministrator: false, Now.AddHours(3)).IsSuccess);
        Assert.Equal(Now.AddHours(2), ticket.WaitingSince);
        Assert.Equal(Now.AddHours(3), ticket.LastActivityAt);

        Assert.True(ticket.MarkRead(byAdministrator: true));
        Assert.False(ticket.MarkRead(byAdministrator: true));
    }

    [Fact]
    public void A_resolved_ticket_takes_no_reply_until_the_manager_reopens_it_within_14_days()
    {
        var ticket = Ticket.Open(TicketCategory.Other, "Question", 7, Now).Value;
        Assert.True(ticket.Resolve(Now).IsSuccess);
        Assert.Equal(TicketState.Resolved, ticket.State);
        Assert.Null(ticket.WaitingSince);

        Assert.Equal(SupportErrors.TicketNotOpen, Assert.Single(ticket.Reply(false, Now).Errors).Code);
        Assert.Equal(SupportErrors.TicketNotOpen, Assert.Single(ticket.Resolve(Now).Errors).Code);

        Assert.True(ticket.Reopen(Now.AddDays(14)).IsSuccess);
        Assert.Equal(TicketState.WaitingForAdministrator, ticket.State);
        Assert.Equal(Now.AddDays(14), ticket.WaitingSince);
        Assert.Null(ticket.EndedAt);
        Assert.Equal(SupportErrors.ReopenNotAllowed, Assert.Single(ticket.Reopen(Now.AddDays(14)).Errors).Code);

        Assert.True(ticket.Close(Now.AddDays(15)).IsSuccess);
        Assert.Equal(SupportErrors.TicketClosed, Assert.Single(ticket.Close(Now.AddDays(15)).Errors).Code);
        Assert.Equal(SupportErrors.ReopenNotAllowed, Assert.Single(ticket.Reopen(Now.AddDays(29).AddMinutes(1)).Errors).Code);
        Assert.True(ticket.Reopen(Now.AddDays(29)).IsSuccess);
    }

    [Fact]
    public void Only_a_typed_ticket_is_decided_and_an_approval_is_final()
    {
        var plain = Ticket.Open(TicketCategory.Subscription, "Autumn quarter paid", 7, Now).Value;
        Assert.Equal(SupportErrors.ActionNotAvailable, Assert.Single(plain.Decide(TicketDecision.Approved, 1, Now).Errors).Code);

        var route = Ticket.Open(TicketCategory.RouteChange, "New route", 7, Now, requestedRoute: "north-tower").Value;
        Assert.True(route.Decide(TicketDecision.Refused, 1, Now).IsSuccess);
        Assert.Equal(TicketState.Resolved, route.State);
        Assert.Equal(TicketDecision.Refused, route.Decision);

        Assert.True(route.Reopen(Now.AddDays(1)).IsSuccess);
        Assert.True(route.Decide(TicketDecision.Approved, 1, Now.AddDays(1)).IsSuccess);
        Assert.True(route.Reopen(Now.AddDays(2)).IsSuccess);
        Assert.Equal(SupportErrors.ActionNotAvailable, Assert.Single(route.Decide(TicketDecision.Refused, 1, Now.AddDays(2)).Errors).Code);
    }

    [Fact]
    public void A_ticket_keeps_only_its_categorys_data_and_requires_it()
    {
        var errors = Ticket.Open(TicketCategory.RouteChange, "", 7, Now).Errors.Select(e => (e.Code, e.Field)).ToList();
        Assert.Contains((TextRules.Required, "subject"), errors);
        Assert.Contains((TextRules.Required, "route"), errors);
        Assert.Contains((TextRules.Required, "partyId"), Ticket.Open(TicketCategory.ManualVerification, "x", 7, Now).Errors.Select(e => (e.Code, e.Field)));

        var other = Ticket.Open(TicketCategory.Bug, "x", 7, Now, requestedRoute: "north-tower", partyId: 3, mobile: "+989130000001").Value;
        Assert.Null(other.RequestedRoute);
        Assert.Null(other.PartyId);
        Assert.Null(other.Mobile);
        Assert.Equal(TextRules.TooLong, Assert.Single(Ticket.Open(TicketCategory.Bug, new string('x', Ticket.SubjectMaxLength + 1), 7, Now).Errors).Code);
    }

    [Fact]
    public void A_message_is_required_plain_text_within_its_limit()
    {
        Assert.Equal("<b>hi</b>", TicketMessage.Write(1, 7, false, " <b>hi</b> ", Now).Value.Body);
        Assert.Equal(TextRules.Required, Assert.Single(TicketMessage.Write(1, 7, false, "  ", Now).Errors).Code);
        Assert.Equal(TextRules.TooLong, Assert.Single(TicketMessage.Write(1, 7, false, new string('x', TicketMessage.BodyMaxLength + 1), Now).Errors).Code);
    }

    [Theory]
    [InlineData("/sample-tower/my-home", true)]
    [InlineData("https://example.org/", false)]
    [InlineData("//example.org/x", false)]
    [InlineData("/a b", false)]
    [InlineData("/a\\b", false)]
    public void Feedback_names_a_page_of_this_site_only(string page, bool valid)
    {
        var sent = Feedback.Send(7, FeedbackKind.Idea, "Show statements in the bot", page, Now);

        Assert.Equal(valid, sent.IsSuccess);
    }

    [Fact]
    public void Feedback_is_answered_once_and_the_reply_is_unread_until_seen()
    {
        var feedback = Feedback.Send(7, FeedbackKind.Problem, "Dates are cut off on phones", null, Now).Value;
        Assert.Null(feedback.Page);
        Assert.False(feedback.ReplyUnread);

        Assert.Equal(TextRules.Required, Assert.Single(feedback.Answer(" ", 1, Now).Errors).Code);
        Assert.True(feedback.Answer("Fixed in the next release.", 1, Now).IsSuccess);
        Assert.True(feedback.ReplyUnread);
        Assert.Equal(SupportErrors.FeedbackReplied, Assert.Single(feedback.Answer("Again", 1, Now).Errors).Code);

        Assert.True(feedback.MarkReplyRead());
        Assert.False(feedback.MarkReplyRead());
    }
}
