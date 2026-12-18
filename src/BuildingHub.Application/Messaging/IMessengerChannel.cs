using BuildingHub.Domain.Platform;

namespace BuildingHub.Application.Messaging;

/// <summary>
/// One messenger's bot API (ADR 0018): parses its updates into the neutral model and sends neutral messages. The
/// adapter reads the bot's token and proxy from the platform settings itself. Flows never see provider types, so a
/// messenger is added with one adapter (R-0021 NFR-4).
/// </summary>
public interface IMessengerChannel
{
    Messenger Messenger { get; }

    /// <summary>The update in the neutral model, or null for a kind the bot does not handle (or text that is not an
    /// update). Never throws for bad input.</summary>
    IncomingUpdate? Parse(string json);

    /// <summary>Checks the token and returns the bot's user name.</summary>
    Task<ChannelResult<string>> GetBotUserNameAsync(CancellationToken cancellationToken);

    Task<ChannelResult<bool>> SendAsync(OutgoingMessage message, CancellationToken cancellationToken);

    /// <summary>Stops the button's waiting state; Bale requires it even when nothing is shown.</summary>
    Task AnswerCallbackAsync(string callbackId, CancellationToken cancellationToken);

    /// <summary>Deletes a message from the chat: a TOTP code the person typed (step T.3c). Best effort.</summary>
    Task DeleteMessageAsync(long chatId, long messageId, CancellationToken cancellationToken);

    Task<ChannelResult<bool>> SetWebhookAsync(Uri url, CancellationToken cancellationToken);

    Task<ChannelResult<bool>> DeleteWebhookAsync(CancellationToken cancellationToken);

    /// <summary>Long polling: the raw updates from <paramref name="offset"/> on, waiting up to
    /// <paramref name="timeout"/> for one to arrive.</summary>
    Task<ChannelResult<IReadOnlyList<RawUpdate>>> GetUpdatesAsync(long offset, TimeSpan timeout, CancellationToken cancellationToken);
}

/// <summary>An update as the messenger sent it, with its ID for the polling offset.</summary>
public sealed record RawUpdate(long UpdateId, string Json);

/// <summary>The outcome of a call to the messenger. <see cref="Permanent"/> failures are not retried (a chat that never
/// started the bot); <see cref="RetryAfter"/> is the messenger's own wait after a rate limit.</summary>
public sealed record ChannelResult<T>(bool Ok, T? Value, string? Error, bool Permanent = false, TimeSpan? RetryAfter = null);

public static class ChannelResult
{
    public static ChannelResult<T> Success<T>(T value) => new(true, value, null);

    public static ChannelResult<T> Failure<T>(string error, bool permanent = false, TimeSpan? retryAfter = null) =>
        new(false, default, error, permanent, retryAfter);
}

/// <summary>
/// An update in the neutral model. <see cref="ChatId"/> and <see cref="SenderId"/> are the messenger's own IDs; only
/// <see cref="SenderId"/> identifies a person (never a handle; ADR 0018). <see cref="Forwarded"/> is true for a
/// message forwarded from elsewhere, which can never prove a contact.
/// </summary>
public sealed record IncomingUpdate(
    long UpdateId,
    long ChatId,
    bool PrivateChat,
    long SenderId,
    string? SenderFirstName,
    string? LanguageCode,
    string? Text,
    SharedContact? Contact,
    string? CallbackId,
    string? CallbackData,
    bool Forwarded,
    long? MessageId = null);

/// <summary>A shared contact card. <see cref="UserId"/> is the messenger user the card belongs to, when it is one.</summary>
public sealed record SharedContact(string PhoneNumber, long? UserId, string? FirstName, string? LastName);

/// <summary>A message to a chat. The text is plain; the adapter neutralises the messenger's formatting in it.</summary>
public sealed record OutgoingMessage(long ChatId, string Text, Keyboard? Keyboard = null);

/// <summary>Buttons under or instead of the keyboard.</summary>
public abstract record Keyboard;

/// <summary>A keyboard with one button that shares the person's own contact.</summary>
public sealed record ContactRequestKeyboard(string ButtonText) : Keyboard;

/// <summary>A keyboard of text suggestions; pressing one sends its text.</summary>
public sealed record SuggestionKeyboard(IReadOnlyList<string> Suggestions) : Keyboard;

/// <summary>Hides a keyboard sent earlier.</summary>
public sealed record RemoveKeyboard : Keyboard;

/// <summary>Buttons in the message, in rows: each either sends <see cref="Choice.Data"/> back or opens a link.</summary>
public sealed record ChoiceKeyboard(IReadOnlyList<IReadOnlyList<Choice>> Rows) : Keyboard;

public sealed record Choice(string Text, string? Data = null, Uri? Url = null);
