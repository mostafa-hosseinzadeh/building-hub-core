using BuildingHub.Application.Common;
using BuildingHub.Domain.Messaging;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Messaging;

/// <summary>
/// Sends the notices waiting in <c>Messaging.OutboundMessage</c> (ADR 0018): oldest first, a few at a time, each
/// attempt saved before the next so a crash never sends one twice in a row. A refusal for good (a chat that never
/// started the bot, or blocked it: 403) gives up; a rate limit waits for the messenger's <c>retry_after</c>; other
/// failures retry with growing delays (<see cref="OutboundMessage.MarkFailed"/>). Run by a worker, and by tests.
/// </summary>
public sealed class Outbox(IAppDb db, MessengerChannels channels, TimeProvider clock)
{
    public const int BatchSize = 20;

    /// <summary>Sends what is due and returns how many messages were tried.</summary>
    public async Task<int> SendDueAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var due = await db.OutboundMessages
            .Where(m => m.Status == OutboundStatus.Pending && m.NextAttemptAt <= now)
            .OrderBy(m => m.NextAttemptAt).ThenBy(m => m.Id)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);
        foreach (var message in due)
        {
            var channel = channels.For(message.Messenger);
            if (channel is null)
            {
                message.MarkFailed(clock.GetUtcNow(), "no adapter", permanent: true, retryAfter: null);
            }
            else
            {
                var sent = await channel.SendAsync(new OutgoingMessage(message.ChatId, message.Text ?? ""), cancellationToken);
                if (sent.Ok)
                {
                    message.MarkSent(clock.GetUtcNow());
                }
                else
                {
                    message.MarkFailed(clock.GetUtcNow(), sent.Error ?? "unknown", sent.Permanent, sent.RetryAfter);
                }
            }

            await db.SaveAsync(cancellationToken);
        }

        return due.Count;
    }
}
