using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;
using BuildingHub.Application.Messaging;
using BuildingHub.Domain.Platform;
using BuildingHub.Infrastructure.Messaging;

namespace BuildingHub.Integration.Tests.Infrastructure;

/// <summary>
/// A Bale channel that sends nothing: it parses updates with the real Bot API mapping and records what the bot sends,
/// so flows are tested against the real webhook, use cases and database (R-0021, step T.3b). Updates are built in the
/// shapes the spike recorded (docs/plan/spikes/m1t-3b-bale-bot.md), with synthetic IDs, names and numbers.
/// </summary>
public sealed class FakeMessenger : IMessengerChannel
{
    private long _updateId;

    public Messenger Messenger => Messenger.Bale;

    public ConcurrentQueue<OutgoingMessage> Sent { get; } = new();

    /// <summary>What the next sends answer; success by default.</summary>
    public Func<OutgoingMessage, ChannelResult<bool>> SendResult { get; set; } = _ => ChannelResult.Success(true);

    public IncomingUpdate? Parse(string json) => BotApiUpdates.Parse(json);

    public Task<ChannelResult<string>> GetBotUserNameAsync(CancellationToken cancellationToken) => Task.FromResult(ChannelResult.Success("sample_hub_bot"));

    public Task<ChannelResult<bool>> SendAsync(OutgoingMessage message, CancellationToken cancellationToken)
    {
        var result = SendResult(message);
        if (result.Ok)
        {
            Sent.Enqueue(message);
        }

        return Task.FromResult(result);
    }

    public Task AnswerCallbackAsync(string callbackId, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>The messages the bot deleted, as (chat, message).</summary>
    public ConcurrentQueue<(long ChatId, long MessageId)> Deleted { get; } = new();

    public Task DeleteMessageAsync(long chatId, long messageId, CancellationToken cancellationToken)
    {
        Deleted.Enqueue((chatId, messageId));
        return Task.CompletedTask;
    }

    public Task<ChannelResult<bool>> SetWebhookAsync(Uri url, CancellationToken cancellationToken) => Task.FromResult(ChannelResult.Success(true));

    public Task<ChannelResult<bool>> DeleteWebhookAsync(CancellationToken cancellationToken) => Task.FromResult(ChannelResult.Success(true));

    public Task<ChannelResult<IReadOnlyList<RawUpdate>>> GetUpdatesAsync(long offset, TimeSpan timeout, CancellationToken cancellationToken) =>
        Task.FromResult(ChannelResult.Success<IReadOnlyList<RawUpdate>>([]));

    /// <summary>The messages sent to <paramref name="chatId"/> so far, and forgets them.</summary>
    public List<OutgoingMessage> TakeFor(long chatId)
    {
        var all = new List<OutgoingMessage>();
        while (Sent.TryDequeue(out var message))
        {
            all.Add(message);
        }

        foreach (var other in all.Where(m => m.ChatId != chatId))
        {
            Sent.Enqueue(other);
        }

        return [.. all.Where(m => m.ChatId == chatId)];
    }

    public long NextUpdateId() => Interlocked.Increment(ref _updateId);

    /// <summary>A text message in the sender's private chat (chat ID equals user ID, as recorded).</summary>
    public string Text(long sender, string text, long? updateId = null, string chatType = "private") =>
        Message(sender, updateId, chatType, m => m["text"] = text);

    /// <summary>A contact card. Bale sends the number as <c>98…</c> without <c>+</c> (spike).</summary>
    public string Contact(long sender, string phone, long? cardUserId, bool forwarded = false) =>
        Message(sender, null, "private", m =>
        {
            var card = new JsonObject { ["phone_number"] = phone, ["first_name"] = "Sample" };
            if (cardUserId is { } id)
            {
                card["user_id"] = id;
            }

            m["contact"] = card;
            if (forwarded)
            {
                m["forward_date"] = 1797600000;
            }
        });

    public string Callback(long sender, string data) => new JsonObject
    {
        ["update_id"] = NextUpdateId(),
        ["callback_query"] = new JsonObject
        {
            ["id"] = NextUpdateId().ToString(CultureInfo.InvariantCulture),
            ["from"] = new JsonObject { ["id"] = sender, ["is_bot"] = false, ["first_name"] = "Sample" },
            ["message"] = new JsonObject
            {
                ["message_id"] = 17,
                ["chat"] = new JsonObject { ["id"] = sender, ["type"] = "private" },
                ["text"] = "menu",
            },
            ["chat_instance"] = sender.ToString(CultureInfo.InvariantCulture),
            ["data"] = data,
        },
    }.ToJsonString();

    private string Message(long sender, long? updateId, string chatType, Action<JsonObject> fill)
    {
        var id = updateId ?? NextUpdateId();
        var message = new JsonObject
        {
            ["message_id"] = id + 1_000_000,
            ["from"] = new JsonObject { ["id"] = sender, ["is_bot"] = false, ["first_name"] = "Sample" },
            ["date"] = 1797607755,
            ["chat"] = new JsonObject { ["id"] = chatType == "private" ? sender : -1000 - sender, ["type"] = chatType },
        };
        fill(message);
        return new JsonObject { ["update_id"] = id, ["message"] = message }.ToJsonString();
    }
}
