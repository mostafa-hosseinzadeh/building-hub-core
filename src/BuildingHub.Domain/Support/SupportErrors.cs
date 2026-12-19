namespace BuildingHub.Domain.Support;

public static class SupportErrors
{
    /// <summary>The ticket is resolved or closed: reopen it before replying (R-0024 FR-2).</summary>
    public const string TicketNotOpen = "support.ticket_not_open";

    /// <summary>The ticket is not resolved or closed, or was closed more than 14 days ago (R-0024 FR-2).</summary>
    public const string ReopenNotAllowed = "support.reopen_not_allowed";

    /// <summary>The ticket is closed already.</summary>
    public const string TicketClosed = "support.ticket_closed";

    /// <summary>The action is not offered for this ticket's category, or it was approved already (R-0024 FR-3).</summary>
    public const string ActionNotAvailable = "support.action_not_available";

    /// <summary>The feedback has a reply already.</summary>
    public const string FeedbackReplied = "support.feedback_replied";
}
