using BuildingHub.Domain.Common;
using BuildingHub.Domain.Platform;

namespace BuildingHub.Domain.Messaging;

/// <summary>
/// A messenger account that verified a mobile in the platform bot (<c>Messaging.MessengerAccount</c>, central; ADR 0018,
/// ADR 0021 point 2). The messenger's own user ID identifies the sender of every update; handles never do. A link is
/// open while <see cref="EndedAt"/> is null: then the account acts as <see cref="PersonId"/> in the bot. One open link
/// per messenger user, and per verified person and messenger. A link ends when the number moves to another messenger
/// account (fault 6), or when the person's number changes; the row stays as history.
/// </summary>
public sealed class MessengerAccount : TrackedEntity
{
    private MessengerAccount()
    {
        VerifiedMobile = "";
    }

    public Messenger Messenger { get; private set; }

    /// <summary>The messenger's user ID (64-bit; Bale documents it may exceed 2^31).</summary>
    public long ProviderUserId { get; private set; }

    /// <summary>The private chat with the bot, where answers and notices go.</summary>
    public long ChatId { get; private set; }

    public long PersonId { get; private set; }

    /// <summary>The mobile the contact share proved, in the normalised form; kept when the link ends.</summary>
    public string VerifiedMobile { get; private set; }

    public DateTimeOffset LinkedAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    public bool IsOpen => EndedAt is null;

    public static MessengerAccount Link(Messenger messenger, long providerUserId, long chatId, long personId, string verifiedMobile, DateTimeOffset now) =>
        new()
        {
            Messenger = messenger,
            ProviderUserId = providerUserId,
            ChatId = chatId,
            PersonId = personId,
            VerifiedMobile = verifiedMobile,
            LinkedAt = now,
        };

    public void End(DateTimeOffset now) => EndedAt ??= now;
}
