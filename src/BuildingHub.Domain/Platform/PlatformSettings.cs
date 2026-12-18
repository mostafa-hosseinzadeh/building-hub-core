using System.Text.RegularExpressions;
using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Platform;

/// <summary>The messengers the platform bot can run on (R-0021); Bale first (owner's decision, 2026-12-14).</summary>
public enum Messenger
{
    Bale,
    Telegram,
}

/// <summary>
/// The installation's own settings, set by the administrator (R-0023 FR-1, FR-6, FR-11): when it was installed, the
/// managers' daily lookup limit, and the platform bot that users verify their mobile with. One row, created by the
/// migration. The bot's token, proxy and webhook secret are stored encrypted (owner's decision at the start of step
/// T.3b): the domain keeps them as opaque protected text and never returns them. Central.
/// </summary>
public sealed partial class PlatformSettings : TrackedEntity
{
    public const int DefaultLookupLimit = 60;
    public const int MaxLookupLimit = 1000;
    public const int BotUserNameMaxLength = 64;
    public const int DefaultMaxBuildingsPerUser = 3;
    public const int MaxBuildingsLimit = 1000;

    private PlatformSettings()
    {
    }

    /// <summary>When the first administrator was created, by the wizard or the <c>--create-admin</c> command; the
    /// wizard is closed for good from then on (R-0023 FR-1).</summary>
    public DateTimeOffset? InstalledAt { get; private set; }

    /// <summary>How many verified mobiles each manager may look up a day (R-0023 FR-6).</summary>
    public int LookupLimitPerDay { get; private set; } = DefaultLookupLimit;

    /// <summary>How many buildings one user may create (R-0023 FR-2), unless their account has its own limit
    /// (owner's decision at the start of step T.3c).</summary>
    public int MaxBuildingsPerUser { get; private set; } = DefaultMaxBuildingsPerUser;

    public Messenger BotMessenger { get; private set; }

    /// <summary>The bot's user name without <c>@</c>; null until the administrator sets it.</summary>
    public string? BotUserName { get; private set; }

    /// <summary>The link users open to start the bot, or null while it is not set.</summary>
    public string? BotLink => BotUserName is null ? null : BotMessenger switch
    {
        Messenger.Bale => $"https://ble.ir/{BotUserName}",
        Messenger.Telegram => $"https://t.me/{BotUserName}",
        _ => null,
    };

    /// <summary>The bot token, protected by the application's data protection keys; null while no bot is set up.</summary>
    public string? BotTokenProtected { get; private set; }

    /// <summary>The HTTP proxy for the messenger's API (risk K10), protected; null for none.</summary>
    public string? BotProxyProtected { get; private set; }

    /// <summary>The secret path segment of the webhook URL, protected; renewed with every new token.</summary>
    public string? BotWebhookSecretProtected { get; private set; }

    /// <summary>When the administrator last connected the bot successfully (token checked, webhook set).</summary>
    public DateTimeOffset? BotConnectedAt { get; private set; }

    public bool BotConfigured => BotTokenProtected is not null;

    /// <summary>Sets a new token with a new webhook secret; the bot must be connected again.</summary>
    public void SetBotToken(string tokenProtected, string webhookSecretProtected)
    {
        BotTokenProtected = tokenProtected;
        BotWebhookSecretProtected = webhookSecretProtected;
        BotConnectedAt = null;
    }

    public void ClearBotToken()
    {
        BotTokenProtected = null;
        BotWebhookSecretProtected = null;
        BotConnectedAt = null;
    }

    public void SetBotProxy(string? proxyProtected) => BotProxyProtected = proxyProtected;

    /// <summary>The token was accepted by the messenger, which also gave the bot's user name.</summary>
    public void MarkBotConnected(string userName, DateTimeOffset now)
    {
        BotUserName = userName;
        BotConnectedAt = now;
    }

    public Result<PlatformSettings> Update(int lookupLimitPerDay, Messenger botMessenger, string? botUserName, int? maxBuildingsPerUser = null)
    {
        var errors = new List<DomainError>();
        if (maxBuildingsPerUser is < 0 or > MaxBuildingsLimit)
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "maxBuildingsPerUser"));
        }

        if (lookupLimitPerDay is < 1 or > MaxLookupLimit)
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "lookupLimitPerDay"));
        }

        if (!Enum.IsDefined(botMessenger))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "botMessenger"));
        }

        var userName = botUserName?.Trim().TrimStart('@');
        if (string.IsNullOrEmpty(userName))
        {
            userName = null;
        }
        else if (userName.Length > BotUserNameMaxLength || !BotUserNameFormat().IsMatch(userName))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "botUserName"));
        }

        if (errors.Count > 0)
        {
            return Result.Failure<PlatformSettings>(errors);
        }

        LookupLimitPerDay = lookupLimitPerDay;
        MaxBuildingsPerUser = maxBuildingsPerUser ?? MaxBuildingsPerUser;
        BotMessenger = botMessenger;
        BotUserName = userName;
        return this;
    }

    /// <summary>Messenger user names: Latin letters, digits and underscores, starting with a letter.</summary>
    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{2,}$", RegexOptions.CultureInvariant)]
    private static partial Regex BotUserNameFormat();
}
