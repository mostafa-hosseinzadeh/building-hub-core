using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Support;
using BuildingHub.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Feedback = BuildingHub.Domain.Support.Feedback;
using Kind = BuildingHub.Domain.Support.FeedbackKind;

namespace BuildingHub.Application.Support;

/// <summary>
/// Feedback from every signed-in user to the administrator (R-0024 FR-5, FR-7, AC-3; step T.4). A user sees only their
/// own feedback and its reply; the administrator sees all of it with the sender's name, never building data. Audited in
/// the platform's chain without the text.
/// </summary>
public sealed class Feedbacks(IAppDb db, IUserAccounts users, AuditLog audit, IRequestContext request, SupportNotices notices, TimeProvider clock)
{
    /// <summary>The most of their own feedback a user is shown, newest first.</summary>
    public const int OwnListLimit = 200;

    public async Task<Result<FeedbackItem>> SendAsync(SendFeedbackRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!Enum.IsDefined(input.Kind))
        {
            return new DomainError(TextRules.InvalidFormat, "kind");
        }

        var userId = request.UserId!.Value;
        var sent = Feedback.Send(userId, (Kind)(int)input.Kind, input.Message, input.Page, clock.GetUtcNow());
        if (!sent.IsSuccess)
        {
            return Result.Failure<FeedbackItem>(sent.Errors);
        }

        var saved = await db.InTransactionAsync<FeedbackItem>(
            async token =>
            {
                notices.Reset();
                var feedback = Feedback.Send(userId, (Kind)(int)input.Kind, input.Message, input.Page, clock.GetUtcNow()).Value;
                db.Feedback.Add(feedback);
                await db.SaveAsync(token);
                audit.Record("support.feedback_sent", nameof(Feedback), feedback.Id, new { Kind = feedback.Kind.ToString() });
                await notices.NotifyAsync(await notices.AdministratorsAsync(userId, token), "FeedbackSubject", [], "FeedbackSent", [feedback.Kind], token);
                await db.SaveAsync(token);
                return Own(feedback, feedback.ReplyUnread);
            },
            cancellationToken);
        await notices.SendEmailsAsync(cancellationToken);
        return saved;
    }

    /// <summary>The user's own feedback, newest first (AC-3); the replies count as seen from now on.</summary>
    public async Task<IReadOnlyList<FeedbackItem>> ListOwnAsync(CancellationToken cancellationToken)
    {
        var userId = request.UserId!.Value;
        var mine = await db.Feedback.Where(f => f.UserId == userId)
            .OrderByDescending(f => f.SentAt).ThenByDescending(f => f.Id)
            .Take(OwnListLimit)
            .ToListAsync(cancellationToken);

        // The list shows which replies are new before they count as seen.
        var items = mine.Select(f => Own(f, f.ReplyUnread)).ToList();
        if (mine.Where(f => f.MarkReplyRead()).ToList().Count > 0)
        {
            await db.SaveAsync(cancellationToken);
        }

        return items;
    }

    /// <summary>All feedback for the administrator, newest first, by kind and whether it has a reply.</summary>
    public async Task<Result<PagedList<FeedbackAdminItem>>> ListAllAsync(string? kind, bool? answered, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var query = ListQuery.Parse(null, null, page, pageSize);
        var errors = new List<DomainError>(query.Errors);
        Kind? wanted = null;
        if (kind is not null)
        {
            if (kind.Length > 0 && !char.IsAsciiDigit(kind[0]) && Enum.TryParse<Kind>(kind, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed))
            {
                wanted = parsed;
            }
            else
            {
                errors.Add(new DomainError(TextRules.InvalidFormat, "kind"));
            }
        }

        if (errors.Count > 0)
        {
            return Result.Failure<PagedList<FeedbackAdminItem>>(errors);
        }

        var all = db.Feedback.AsNoTracking();
        if (wanted is { } k)
        {
            all = all.Where(f => f.Kind == k);
        }

        if (answered is { } a)
        {
            all = a ? all.Where(f => f.Reply != null) : all.Where(f => f.Reply == null);
        }

        var total = await all.CountAsync(cancellationToken);
        var items = await all.OrderByDescending(f => f.SentAt).ThenByDescending(f => f.Id)
            .Skip(query.Value.Skip).Take(query.Value.PageSize).ToListAsync(cancellationToken);
        var senders = await users.FindManyAsync([.. items.Select(f => f.UserId).Distinct()], cancellationToken);
        return new PagedList<FeedbackAdminItem>([.. items.Select(f => Admin(f, senders))], query.Value.Page, query.Value.PageSize, total);
    }

    public async Task<Result<FeedbackAdminItem>> ReplyAsync(long id, FeedbackReplyRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var feedback = await db.Feedback.SingleOrDefaultAsync(f => f.Id == id, cancellationToken);
        if (feedback is null)
        {
            return new DomainError(Contracts.Errors.ErrorCodes.NotFound);
        }

        var answered = feedback.Answer(input.Reply, request.UserId!.Value, clock.GetUtcNow());
        if (!answered.IsSuccess)
        {
            return Result.Failure<FeedbackAdminItem>(answered.Errors);
        }

        notices.Reset();
        audit.Record("support.feedback_replied", nameof(Feedback), feedback.Id, new { Kind = feedback.Kind.ToString(), feedback.UserId });
        await notices.NotifyAsync([feedback.UserId], "FeedbackSubject", [], "FeedbackReplied", [], cancellationToken);
        try
        {
            await db.SaveAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another administrator answered at the same moment.
            notices.Reset();
            return new DomainError(Domain.Support.SupportErrors.FeedbackReplied);
        }

        await notices.SendEmailsAsync(cancellationToken);
        return Admin(feedback, await users.FindManyAsync([feedback.UserId], cancellationToken));
    }

    private static FeedbackItem Own(Feedback f, bool replyUnread) =>
        new(f.Id, (FeedbackKind)(int)f.Kind, f.Message, f.Page, f.SentAt, f.Reply, f.RepliedAt, replyUnread);

    private static FeedbackAdminItem Admin(Feedback f, IReadOnlyDictionary<long, AccountInfo> senders) =>
        new(
            f.Id,
            (FeedbackKind)(int)f.Kind,
            f.Message,
            f.Page,
            f.SentAt,
            f.UserId,
            senders.TryGetValue(f.UserId, out var sender) ? sender.DisplayName : "",
            f.Reply,
            f.RepliedAt);
}
