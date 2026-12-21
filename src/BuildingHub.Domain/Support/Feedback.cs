using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Support;

public enum FeedbackKind
{
    Idea,
    Problem,
    Praise,
}

/// <summary>
/// Feedback from any signed-in user to the administrator (<c>Support.Feedback</c>, central; R-0024 FR-5; step T.4): a
/// kind, a plain-text message (NFR-1) and, if the sender chose to include it, the page it concerns. No building data is
/// attached. The administrator answers once; the sender sees their own feedback and the reply, and the reply stays
/// unread until they list their feedback (FR-7). It may carry one screenshot (R-0017).
/// </summary>
public sealed class Feedback : TrackedEntity
{
    public const int MessageMaxLength = 4000;

    public const int PageMaxLength = 300;

    private Feedback()
    {
        Message = "";
    }

    public long UserId { get; private set; }

    public FeedbackKind Kind { get; private set; }

    public string Message { get; private set; }

    /// <summary>The site path the feedback concerns, such as <c>/sample-tower/my-home</c>; null when not given.</summary>
    public string? Page { get; private set; }

    /// <summary>The screenshot, an image the sender uploaded; null when none was sent.</summary>
    public long? ScreenshotFileId { get; private set; }

    public DateTimeOffset SentAt { get; private set; }

    public string? Reply { get; private set; }

    public DateTimeOffset? RepliedAt { get; private set; }

    public long? RepliedByUserId { get; private set; }

    /// <summary>True from the reply until the sender has seen it.</summary>
    public bool ReplyUnread { get; private set; }

    public static Result<Feedback> Send(long userId, FeedbackKind kind, string? message, string? page, DateTimeOffset now, long? screenshotFileId = null)
    {
        var errors = new List<DomainError>();
        var text = TextRules.RequiredText(message, MessageMaxLength, "message", errors);
        var path = TextRules.OptionalText(page, PageMaxLength, "page", errors);

        // A path of this site only: never a link to elsewhere.
        if (path is not null && (!path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal) || path.Contains('\\', StringComparison.Ordinal) || path.Any(char.IsWhiteSpace)))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "page"));
        }

        return errors.Count > 0
            ? Result.Failure<Feedback>(errors)
            : new Feedback { UserId = userId, Kind = kind, Message = text, Page = path, SentAt = now, ScreenshotFileId = screenshotFileId };
    }

    public Result<bool> Answer(string? reply, long administratorId, DateTimeOffset now)
    {
        if (Reply is not null)
        {
            return new DomainError(SupportErrors.FeedbackReplied);
        }

        var errors = new List<DomainError>();
        var text = TextRules.RequiredText(reply, MessageMaxLength, "reply", errors);
        if (errors.Count > 0)
        {
            return Result.Failure<bool>(errors);
        }

        Reply = text;
        RepliedAt = now;
        RepliedByUserId = administratorId;
        ReplyUnread = true;
        return true;
    }

    /// <summary>The sender saw the reply. True when it changed.</summary>
    public bool MarkReplyRead()
    {
        var was = ReplyUnread;
        ReplyUnread = false;
        return was;
    }
}
