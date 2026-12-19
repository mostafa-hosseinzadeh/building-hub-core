using System.Globalization;
using System.Resources;
using BuildingHub.Application.Access;
using BuildingHub.Application.Common;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Messaging;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Support;

/// <summary>
/// Tells the other side of a ticket or feedback that something happened (R-0024 FR-7). In the app, the unread flags of
/// tickets and feedback do it. Besides, a short notice goes to each recipient's chat with the platform bot, through the
/// outbox in the same transaction, and by email after the change is committed (<see cref="SendEmailsAsync"/>), where
/// configured. Notices carry the ticket number and category only, never text a user wrote, so the bot's formatting
/// cannot be steered by user input.
/// </summary>
public sealed class SupportNotices(IAppDb db, IEmailNotices email, TimeProvider clock)
{
    private static readonly ResourceManager Resources = new("BuildingHub.Application.Support.SupportText", typeof(SupportNotices).Assembly);
    private static readonly CultureInfo Persian = CultureInfo.GetCultureInfo("fa");

    private readonly List<(IReadOnlyCollection<long> Users, Func<bool, (string Subject, string Body)> Text)> _emails = [];

    /// <summary>The text named <paramref name="name"/>, formatted.</summary>
    public static string Text(bool persian, string name, params object[] values) =>
        string.Format(
            persian ? Persian : CultureInfo.InvariantCulture,
            Resources.GetString(name, persian ? Persian : CultureInfo.InvariantCulture) ?? throw new InvalidOperationException($"Support text {name} is missing."),
            values);

    /// <summary>Forgets the email notices of an attempt that is being repeated or failed.</summary>
    public void Reset() => _emails.Clear();

    /// <summary>The active administrators but <paramref name="except"/>.</summary>
    public async Task<IReadOnlyCollection<long>> AdministratorsAsync(long? except, CancellationToken cancellationToken)
    {
        var today = UserRoles.PlatformDate(clock.GetUtcNow());
        return await db.RoleAssignments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.TenantId == null && a.Role == Role.Administrator && a.FromDate <= today && (a.ToDate == null || a.ToDate >= today) && a.UserId != null && a.UserId != except)
            .Select(a => a.UserId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    /// <summary>The building's active managers but <paramref name="except"/>.</summary>
    public async Task<IReadOnlyCollection<long>> ManagersAsync(long tenantId, long? except, CancellationToken cancellationToken) =>
        await db.ManagementTerms.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.TenantId == tenantId && t.EndedAt == null && t.UserId != except)
            .Select(t => t.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

    /// <summary>Queues the notice for the chats of <paramref name="userIds"/> and remembers it for email.</summary>
    public async Task NotifyAsync(IReadOnlyCollection<long> userIds, string subjectName, object[] subjectValues, string bodyName, object[] bodyValues, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        if (userIds.Count == 0)
        {
            return;
        }

        // The bot speaks Persian, as the platform bot does (Bale sends no language).
        var now = clock.GetUtcNow();
        var chats = await (from a in db.MessengerAccounts
                           join p in db.VerifiedPersons on a.PersonId equals p.Id
                           where a.EndedAt == null && p.UserAccountId != null && userIds.Contains(p.UserAccountId.Value)
                           select new { a.Messenger, a.ChatId }).ToListAsync(cancellationToken);
        foreach (var chat in chats)
        {
            db.OutboundMessages.Add(OutboundMessage.Queue(chat.Messenger, chat.ChatId, Text(true, bodyName, Localize(true, bodyValues)), now));
        }

        _emails.Add((userIds, persian => (Text(persian, subjectName, Localize(persian, subjectValues)), Text(persian, bodyName, Localize(persian, bodyValues)))));
    }

    /// <summary>Queues the remembered email notices; call after the change is committed.</summary>
    public async Task SendEmailsAsync(CancellationToken cancellationToken)
    {
        foreach (var (users, text) in _emails)
        {
            await email.QueueAsync(users, text, cancellationToken);
        }

        _emails.Clear();
    }

    /// <summary>Enum values become their localized names (<c>CategoryBug</c>, <c>KindIdea</c>).</summary>
    private static object[] Localize(bool persian, object[] values) =>
        [.. values.Select(v => v switch
        {
            Domain.Support.TicketCategory category => Text(persian, "Category" + category),
            Domain.Support.FeedbackKind kind => Text(persian, "Kind" + kind),
            _ => v,
        })];
}
