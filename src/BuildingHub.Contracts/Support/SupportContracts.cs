using System.Text.Json.Serialization;
using BuildingHub.Contracts.Files;

namespace BuildingHub.Contracts.Support;

/// <summary>What a ticket is about (R-0024 FR-1). <c>RouteChange</c> and <c>ManualVerification</c> are typed tickets
/// whose action the administrator takes in the ticket (FR-3).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TicketCategory>))]
public enum TicketCategory
{
    RouteChange,
    ManualVerification,
    AccountRecovery,
    BackupRestore,
    Subscription,
    Bug,
    Other,
}

[JsonConverter(typeof(JsonStringEnumConverter<TicketState>))]
public enum TicketState
{
    Open,
    WaitingForManager,
    WaitingForAdministrator,
    Resolved,
    Closed,
}

[JsonConverter(typeof(JsonStringEnumConverter<TicketDecision>))]
public enum TicketDecision
{
    Approved,
    Refused,
}

[JsonConverter(typeof(JsonStringEnumConverter<FeedbackKind>))]
public enum FeedbackKind
{
    Idea,
    Problem,
    Praise,
}

/// <summary>A new ticket. <c>Route</c> is required for a route change, <c>PartyId</c> (a Real building record with a
/// mobile, not linked to a verified person) for a manual verification; both are ignored for other categories. <c>FileIds</c>
/// are up to 5 uploads of the sender (<c>POST files</c>), attached to the message.</summary>
public sealed record OpenTicketRequest(TicketCategory Category, string? Subject, string? Message, string? Route, long? PartyId, IReadOnlyList<long>? FileIds = null);

/// <summary>A message with up to 5 uploads of the sender (<c>POST files</c>); files need a message.</summary>
public sealed record TicketMessageRequest(string? Message, IReadOnlyList<long>? FileIds = null);

/// <summary>The administrator's decision on a typed ticket. A refusal needs a message; an approval may carry one. For a
/// manual verification, <c>Message</c> says how the number was checked, and it is the audited reason.</summary>
public sealed record TicketDecisionRequest(TicketDecision Decision, string? Message);

/// <summary>A ticket in a list. <c>Unread</c> is for the side asking: something happened since it last opened it.
/// <c>WaitingSince</c> is set while the ticket waits for the administrator.</summary>
public sealed record TicketSummary(
    long Id,
    long BuildingId,
    string? BuildingRoute,
    string BuildingName,
    TicketCategory Category,
    string Subject,
    TicketState State,
    DateTimeOffset OpenedAt,
    DateTimeOffset LastActivityAt,
    DateTimeOffset? WaitingSince,
    bool Unread);

/// <summary>The administrator's ticket list (R-0024 FR-4): a page, and since when the oldest unanswered ticket of any
/// building has waited, whatever the filters.</summary>
public sealed record TicketList(IReadOnlyList<TicketSummary> Items, int Page, int PageSize, int Total, DateTimeOffset? OldestUnansweredSince);

public sealed record TicketMessageItem(long Id, bool ByAdministrator, string Author, string Body, DateTimeOffset SentAt, IReadOnlyList<FileItem> Attachments);

/// <summary>A route-change ticket's data (R-0024 FR-3): the building's route now, the one asked for, and whether it is
/// still free and valid (R-0023 FR-3); <c>Problem</c> gives the error code when it is not.</summary>
public sealed record RouteChangeData(string? CurrentRoute, string RequestedRoute, bool Available, string? Problem);

/// <summary>A manual-verification ticket's data: the building record and the mobile it had when the ticket was opened;
/// <c>VerifiedPersonId</c> once a verified person holds that mobile.</summary>
public sealed record ManualVerificationData(long PartyId, string PartyName, string Mobile, bool Linked, long? VerifiedPersonId);

/// <summary>A ticket with its messages. <c>MaxFileSize</c> is the largest attachment its building takes, in bytes (R-0017
/// FR-1).</summary>
public sealed record TicketDetails(
    TicketSummary Ticket,
    string OpenedBy,
    DateTimeOffset? EndedAt,
    bool CanReopen,
    TicketDecision? Decision,
    DateTimeOffset? DecidedAt,
    RouteChangeData? RouteChange,
    ManualVerificationData? ManualVerification,
    IReadOnlyList<TicketMessageItem> Messages,
    Billing.SubscriptionClaimItem? SubscriptionClaim = null,
    long MaxFileSize = Files.FileLimits.DefaultMaxSize);

/// <summary>New feedback; <c>ScreenshotFileId</c> is an image the sender uploaded (<c>POST files</c>).</summary>
public sealed record SendFeedbackRequest(FeedbackKind Kind, string? Message, string? Page, long? ScreenshotFileId = null);

public sealed record FeedbackReplyRequest(string? Reply);

/// <summary>Feedback as its sender sees it.</summary>
public sealed record FeedbackItem(long Id, FeedbackKind Kind, string Message, string? Page, DateTimeOffset SentAt, string? Reply, DateTimeOffset? RepliedAt, bool ReplyUnread, FileItem? Screenshot = null);

/// <summary>Feedback as the administrator sees it, with the sender's name; no building data (R-0024 FR-5).</summary>
public sealed record FeedbackAdminItem(long Id, FeedbackKind Kind, string Message, string? Page, DateTimeOffset SentAt, long UserId, string Sender, string? Reply, DateTimeOffset? RepliedAt, FileItem? Screenshot = null);

/// <summary>What waits for the signed-in user (R-0024 FR-7): tickets of the buildings they manage with something
/// unread, and feedback replies they have not seen; for the administrator also tickets with something unread and
/// feedback without a reply.</summary>
public sealed record SupportSummary(int UnreadTickets, int UnreadFeedbackReplies, int? AdministratorUnreadTickets, int? UnansweredFeedback);
