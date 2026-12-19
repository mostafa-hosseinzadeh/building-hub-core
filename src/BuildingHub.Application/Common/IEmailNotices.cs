namespace BuildingHub.Application.Common;

/// <summary>Email notices to accounts (R-0024 FR-7): queued for each account with an email address, in the account's
/// language, when email is configured; nothing happens otherwise. Queue only after the change is committed.</summary>
public interface IEmailNotices
{
    /// <summary>Queues a notice to each of <paramref name="userIds"/> that has an email address; <paramref name="text"/>
    /// gives the subject and body in Persian (true) or English (false).</summary>
    Task QueueAsync(IReadOnlyCollection<long> userIds, Func<bool, (string Subject, string Body)> text, CancellationToken cancellationToken);
}
