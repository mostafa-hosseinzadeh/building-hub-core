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
/// migration. The bot's token and proxy join with the bot itself in step T.3b. Central.
/// </summary>
public sealed partial class PlatformSettings : TrackedEntity
{
    public const int DefaultLookupLimit = 60;
    public const int MaxLookupLimit = 1000;
    public const int BotUserNameMaxLength = 64;

    private PlatformSettings()
    {
    }

    /// <summary>When the first administrator was created, by the wizard or the <c>--create-admin</c> command; the
    /// wizard is closed for good from then on (R-0023 FR-1).</summary>
    public DateTimeOffset? InstalledAt { get; private set; }

    /// <summary>How many verified mobiles each manager may look up a day (R-0023 FR-6).</summary>
    public int LookupLimitPerDay { get; private set; } = DefaultLookupLimit;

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

    public Result<PlatformSettings> Update(int lookupLimitPerDay, Messenger botMessenger, string? botUserName)
    {
        var errors = new List<DomainError>();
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
        BotMessenger = botMessenger;
        BotUserName = userName;
        return this;
    }

    /// <summary>Messenger user names: Latin letters, digits and underscores, starting with a letter.</summary>
    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{2,}$", RegexOptions.CultureInvariant)]
    private static partial Regex BotUserNameFormat();
}
