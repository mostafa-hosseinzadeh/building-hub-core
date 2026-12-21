using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Support;

/// <summary>What a ticket is about (R-0024 FR-1). Route change and manual verification are typed: they carry the data
/// the administrator needs and offer the action in the ticket (FR-3). Manual verification replaced number release,
/// which the manager does in the building (owner's decision at the start of step T.4); subscription gets its payment
/// claim and action with step T.5.</summary>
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

/// <summary>Where a ticket stands (R-0024 FR-2).</summary>
public enum TicketState
{
    /// <summary>Opened by the manager; the administrator has not answered yet.</summary>
    Open,

    /// <summary>The administrator answered; it is the manager's turn.</summary>
    WaitingForManager,

    /// <summary>The manager answered, or reopened the ticket; it is the administrator's turn.</summary>
    WaitingForAdministrator,

    /// <summary>The administrator resolved it, with or without the typed action.</summary>
    Resolved,

    /// <summary>The manager closed it.</summary>
    Closed,
}

/// <summary>The administrator's decision on a typed ticket's action (R-0024 FR-3).</summary>
public enum TicketDecision
{
    Approved,
    Refused,
}

/// <summary>
/// A manager's ticket to the administrator (<c>Support.Ticket</c>, R-0024 FR-1 to FR-4; step T.4). It belongs to the
/// building it was opened for; the administrator reads every building's tickets. Its thread is in
/// <see cref="TicketMessage"/>. A ticket waits for the administrator from the moment it is opened, answered by the
/// manager or reopened until the administrator answers, resolves or decides (<see cref="WaitingSince"/>), which gives the
/// age of the oldest unanswered ticket (FR-4). Each side has an unread flag, raised by the other side's action and
/// lowered when the side opens the ticket (FR-7).
/// </summary>
public sealed class Ticket : TrackedEntity, ITenantOwned
{
    public const int SubjectMaxLength = 200;

    /// <summary>How long after it was resolved or closed the manager may reopen a ticket (R-0024 FR-2).</summary>
    public static readonly TimeSpan ReopenPeriod = TimeSpan.FromDays(14);

    private Ticket()
    {
        Subject = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public TicketCategory Category { get; private set; }

    public string Subject { get; private set; }

    public TicketState State { get; private set; }

    public long OpenedByUserId { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }

    /// <summary>The time of the last message or state change.</summary>
    public DateTimeOffset LastActivityAt { get; private set; }

    /// <summary>Since when the ticket waits for the administrator's answer; null while it does not.</summary>
    public DateTimeOffset? WaitingSince { get; private set; }

    /// <summary>When it was last resolved or closed; null while it is open.</summary>
    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>A route-change ticket's requested route, lower case (R-0024 FR-3).</summary>
    public string? RequestedRoute { get; private set; }

    /// <summary>A manual-verification ticket's building record (R-0024 FR-3, revised).</summary>
    public long? PartyId { get; private set; }

    /// <summary>A manual-verification ticket's mobile, copied from the record when the ticket was opened.</summary>
    public string? Mobile { get; private set; }

    public TicketDecision? Decision { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    public long? DecidedByUserId { get; private set; }

    public bool UnreadByManager { get; private set; }

    public bool UnreadByAdministrator { get; private set; }

    public bool IsTyped => Category is TicketCategory.RouteChange or TicketCategory.ManualVerification;

    public bool IsActive => State is TicketState.Open or TicketState.WaitingForManager or TicketState.WaitingForAdministrator;

    /// <summary>Opens a ticket. The typed data is checked by the use case, which knows the building; here only that the
    /// category's own field is there and the others are not.</summary>
    public static Result<Ticket> Open(TicketCategory category, string? subject, long openedByUserId, DateTimeOffset now, string? requestedRoute = null, long? partyId = null, string? mobile = null)
    {
        var errors = new List<DomainError>();
        var text = TextRules.RequiredText(subject, SubjectMaxLength, "subject", errors);
        if (category == TicketCategory.RouteChange && requestedRoute is null)
        {
            errors.Add(new DomainError(TextRules.Required, "route"));
        }

        if (category == TicketCategory.ManualVerification && partyId is null)
        {
            errors.Add(new DomainError(TextRules.Required, "partyId"));
        }

        if (errors.Count > 0)
        {
            return Result.Failure<Ticket>(errors);
        }

        return new Ticket
        {
            Category = category,
            Subject = text,
            State = TicketState.Open,
            OpenedByUserId = openedByUserId,
            OpenedAt = now,
            LastActivityAt = now,
            WaitingSince = now,
            RequestedRoute = category == TicketCategory.RouteChange ? requestedRoute : null,
            PartyId = category == TicketCategory.ManualVerification ? partyId : null,
            Mobile = category == TicketCategory.ManualVerification ? mobile : null,
            UnreadByAdministrator = true,
        };
    }

    /// <summary>A reply on an active ticket. The manager's reply passes the turn to the administrator, who then waits to
    /// answer; the administrator's reply passes it to the manager.</summary>
    public Result<bool> Reply(bool byAdministrator, DateTimeOffset now)
    {
        if (!IsActive)
        {
            return new DomainError(SupportErrors.TicketNotOpen);
        }

        if (byAdministrator)
        {
            State = TicketState.WaitingForManager;
            WaitingSince = null;
        }
        else
        {
            State = TicketState.WaitingForAdministrator;
            WaitingSince ??= now;
        }

        Touch(byAdministrator, now);
        return true;
    }

    /// <summary>The administrator resolves an active ticket.</summary>
    public Result<bool> Resolve(DateTimeOffset now)
    {
        if (!IsActive)
        {
            return new DomainError(SupportErrors.TicketNotOpen);
        }

        End(TicketState.Resolved, byAdministrator: true, now);
        return true;
    }

    /// <summary>The administrator approves or refuses a typed ticket's action (R-0024 FR-3); either resolves it. A refused
    /// ticket that the manager reopened may be decided again; an approved one may not.</summary>
    public Result<bool> Decide(TicketDecision decision, long administratorId, DateTimeOffset now)
    {
        if (!IsActive)
        {
            return new DomainError(SupportErrors.TicketNotOpen);
        }

        if (!IsTyped || Decision == TicketDecision.Approved)
        {
            return new DomainError(SupportErrors.ActionNotAvailable);
        }

        Decision = decision;
        DecidedAt = now;
        DecidedByUserId = administratorId;
        End(TicketState.Resolved, byAdministrator: true, now);
        return true;
    }

    /// <summary>The manager closes the ticket, whatever its state but closed.</summary>
    public Result<bool> Close(DateTimeOffset now)
    {
        if (State == TicketState.Closed)
        {
            return new DomainError(SupportErrors.TicketClosed);
        }

        End(TicketState.Closed, byAdministrator: false, now);
        return true;
    }

    /// <summary>The manager reopens a resolved or closed ticket within <see cref="ReopenPeriod"/>; it waits for the
    /// administrator again.</summary>
    public Result<bool> Reopen(DateTimeOffset now)
    {
        if (IsActive || EndedAt is not { } ended || now - ended > ReopenPeriod)
        {
            return new DomainError(SupportErrors.ReopenNotAllowed);
        }

        State = TicketState.WaitingForAdministrator;
        EndedAt = null;
        WaitingSince = now;
        Touch(byAdministrator: false, now);
        return true;
    }

    /// <summary>The side opened the ticket: its unread flag is lowered. True when it changed.</summary>
    public bool MarkRead(bool byAdministrator)
    {
        var was = byAdministrator ? UnreadByAdministrator : UnreadByManager;
        if (byAdministrator)
        {
            UnreadByAdministrator = false;
        }
        else
        {
            UnreadByManager = false;
        }

        return was;
    }

    private void End(TicketState state, bool byAdministrator, DateTimeOffset now)
    {
        State = state;
        EndedAt = now;
        WaitingSince = null;
        Touch(byAdministrator, now);
    }

    /// <summary>The other side has something new to read.</summary>
    private void Touch(bool byAdministrator, DateTimeOffset now)
    {
        LastActivityAt = now;
        if (byAdministrator)
        {
            UnreadByManager = true;
        }
        else
        {
            UnreadByAdministrator = true;
        }
    }
}

/// <summary>One message of a ticket's thread (<c>Support.TicketMessage</c>, R-0024 FR-2): plain text, shown escaped
/// (NFR-1). Its files are in <see cref="TicketAttachment"/>.</summary>
public sealed class TicketMessage : TrackedEntity, ITenantOwned
{
    public const int BodyMaxLength = 4000;

    private TicketMessage()
    {
        Body = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long TicketId { get; private set; }

    public long AuthorUserId { get; private set; }

    /// <summary>True for the administrator's side, false for the building's.</summary>
    public bool ByAdministrator { get; private set; }

    public string Body { get; private set; }

    public DateTimeOffset SentAt { get; private set; }

    /// <summary>A message; <paramref name="field"/> names the input for the error.</summary>
    public static Result<TicketMessage> Write(long ticketId, long authorUserId, bool byAdministrator, string? body, DateTimeOffset now, string field = "message")
    {
        var errors = new List<DomainError>();
        var text = TextRules.RequiredText(body, BodyMaxLength, field, errors);
        return errors.Count > 0
            ? Result.Failure<TicketMessage>(errors)
            : new TicketMessage { TicketId = ticketId, AuthorUserId = authorUserId, ByAdministrator = byAdministrator, Body = text, SentAt = now };
    }
}

/// <summary>A file of a ticket message (<c>Support.TicketAttachment</c>, R-0024 FR-1): up to <see cref="MaxPerMessage"/>
/// with each message, from either side. It is the file's owner: whoever reads the ticket reads the file (R-0017 FR-4).
/// </summary>
public sealed class TicketAttachment : TrackedEntity, ITenantOwned
{
    public const int MaxPerMessage = 5;

    private TicketAttachment()
    {
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long TicketMessageId { get; private set; }

    public long FileId { get; private set; }

    public static TicketAttachment Of(long ticketMessageId, long fileId) => new() { TicketMessageId = ticketMessageId, FileId = fileId };
}
