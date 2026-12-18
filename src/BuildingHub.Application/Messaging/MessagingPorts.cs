using BuildingHub.Domain.Audit;
using BuildingHub.Domain.Platform;

namespace BuildingHub.Application.Messaging;

/// <summary>Encrypts the bot's secrets for the platform settings (owner's decision at the start of step T.3b);
/// Infrastructure uses ASP.NET Core Data Protection.</summary>
public interface IBotSecrets
{
    string Protect(string value);

    /// <summary>The clear value, or null when <paramref name="protectedValue"/> is null or cannot be read (keys lost).</summary>
    string? Unprotect(string? protectedValue);
}

/// <summary>Addresses on the site that the bot sends: from <c>App:PublicBaseUrl</c>, never from a request's host.</summary>
public interface ISiteLinks
{
    /// <summary>The site's public address, or null while it is not configured.</summary>
    Uri? PublicBaseUrl { get; }

    /// <summary>True when the bot receives updates by long polling instead of a webhook (<c>Messaging:Polling</c>).</summary>
    bool Polling { get; }
}

/// <summary>The adapters of the messengers the platform supports, by messenger.</summary>
public sealed class MessengerChannels(IEnumerable<IMessengerChannel> channels)
{
    public IMessengerChannel? For(Messenger messenger) => channels.FirstOrDefault(c => c.Messenger == messenger);
}

/// <summary>
/// Who acts during a bot update: the account of the verified person behind the sender, and the messenger as the audit
/// channel (R-0021 NFR-1). Set by <see cref="PlatformBot"/> for the scope of one update; the request context reads it
/// before the HTTP user, so use cases called from the bot audit as the person, from the messenger.
/// </summary>
public sealed class BotActor
{
    public bool Active { get; private set; }

    public long? UserId { get; private set; }

    public AuditChannel Channel { get; private set; }

    public void Act(Messenger messenger, long? userId)
    {
        Active = true;
        UserId = userId;
        Channel = messenger switch
        {
            Messenger.Bale => AuditChannel.Bale,
            Messenger.Telegram => AuditChannel.Telegram,
            _ => AuditChannel.System,
        };
    }
}
