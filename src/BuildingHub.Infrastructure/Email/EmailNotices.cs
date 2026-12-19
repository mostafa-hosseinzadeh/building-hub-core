using BuildingHub.Application.Common;
using BuildingHub.Domain.Access;
using BuildingHub.Infrastructure.Access;
using BuildingHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BuildingHub.Infrastructure.Email;

/// <summary>Email notices through the in-memory <see cref="EmailOutbox"/>, in each account's language (Persian unless
/// it chose English). A full queue drops the notice; the change itself is in the app either way.</summary>
public sealed class EmailNotices(BuildingHubDbContext db, EmailOutbox queue, IOptions<EmailOptions> email) : IEmailNotices
{
    public async Task QueueAsync(IReadOnlyCollection<long> userIds, Func<bool, (string Subject, string Body)> text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        ArgumentNullException.ThrowIfNull(text);
        if (!email.Value.IsConfigured || userIds.Count == 0)
        {
            return;
        }

        var recipients = await db.Set<UserAccount>().AsNoTracking()
            .Where(u => userIds.Contains(u.Id) && u.Email != null && u.MergedIntoId == null)
            .Select(u => new { u.Email, u.PreferredLanguage })
            .ToListAsync(cancellationToken);
        foreach (var recipient in recipients)
        {
            var (subject, body) = text(recipient.PreferredLanguage != UiLanguage.En);
            queue.TryEnqueue(new EmailMessage(recipient.Email!, subject, body));
        }
    }
}
