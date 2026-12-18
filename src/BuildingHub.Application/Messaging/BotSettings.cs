using System.Security.Cryptography;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Messaging;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Messaging;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Messaging;

/// <summary>
/// The administrator's set-up of the platform bot (R-0023 FR-11; owner's decision at the start of step T.3b): the
/// token and proxy are stored encrypted and never returned; a new token renews the webhook's secret path segment.
/// Connecting checks the token with the messenger, takes the bot's user name from it, and sets the webhook to
/// <c>{App:PublicBaseUrl}/api/buildinghub/v1/messengers/{messenger}/updates/{secret}</c>, or removes it when the bot
/// polls. Each change is audited in the platform chain, without the secrets.
/// </summary>
public sealed class BotSettings(IAppDb db, IBotSecrets secrets, MessengerChannels channels, ISiteLinks site, AuditLog audit, TimeProvider clock)
{
    public const int TokenMaxLength = 200;
    public const int ProxyMaxLength = 300;

    /// <summary>The path of the webhook under the API prefix, before the secret.</summary>
    public static string WebhookPath(Domain.Platform.Messenger messenger) => $"messengers/{messenger.ToString().ToLowerInvariant()}/updates";

    public async Task<BotSettingsResponse> GetAsync(CancellationToken cancellationToken) =>
        Describe(await db.PlatformSettings.AsNoTracking().SingleAsync(cancellationToken));

    public Task<Result<BotSettingsResponse>> UpdateAsync(UpdateBotSettingsRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<DomainError>();
        var token = input.Token?.Trim();
        if (token is { Length: > 0 } && (token.Length > TokenMaxLength || token.Any(char.IsWhiteSpace) || !token.Contains(':', StringComparison.Ordinal)))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "token"));
        }

        var proxy = input.Proxy?.Trim();
        if (proxy is { Length: > 0 } && (proxy.Length > ProxyMaxLength
            || !Uri.TryCreate(proxy, UriKind.Absolute, out var proxyUri)
            || proxyUri.Scheme is not ("http" or "https" or "socks5")))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "proxy"));
        }

        if (errors.Count > 0)
        {
            return Task.FromResult(Result.Failure<BotSettingsResponse>(errors));
        }

        return db.InTransactionAsync<BotSettingsResponse>(
            async work =>
            {
                var settings = await db.PlatformSettings.SingleAsync(work);
                if (token is not null)
                {
                    if (token.Length == 0)
                    {
                        settings.ClearBotToken();
                    }
                    else
                    {
                        settings.SetBotToken(secrets.Protect(token), secrets.Protect(NewSecret()));
                    }
                }

                if (proxy is not null)
                {
                    settings.SetBotProxy(proxy.Length == 0 ? null : secrets.Protect(proxy));
                }

                audit.Record("platform.bot_settings_changed", "PlatformSettings", settings.Id, new
                {
                    Token = token is null ? "kept" : token.Length == 0 ? "removed" : "replaced",
                    Proxy = proxy is null ? "kept" : proxy.Length == 0 ? "removed" : "replaced",
                });
                await db.SaveAsync(work);
                return Describe(settings);
            },
            cancellationToken);
    }

    /// <summary>Checks the token and sets or removes the webhook.</summary>
    public async Task<Result<BotSettingsResponse>> ConnectAsync(CancellationToken cancellationToken)
    {
        var settings = await db.PlatformSettings.SingleAsync(cancellationToken);
        var channel = channels.For(settings.BotMessenger);
        var secret = secrets.Unprotect(settings.BotWebhookSecretProtected);
        if (!settings.BotConfigured || channel is null || secret is null)
        {
            return new DomainError(MessagingErrors.BotNotConfigured);
        }

        var name = await channel.GetBotUserNameAsync(cancellationToken);
        if (!name.Ok || string.IsNullOrEmpty(name.Value))
        {
            return await RefusedAsync(settings.Id, "get_me", name.Error, cancellationToken);
        }

        if (site.Polling)
        {
            var removed = await channel.DeleteWebhookAsync(cancellationToken);
            if (!removed.Ok)
            {
                return await RefusedAsync(settings.Id, "delete_webhook", removed.Error, cancellationToken);
            }
        }
        else
        {
            if (site.PublicBaseUrl is not { Scheme: "https" } baseUrl)
            {
                return new DomainError(MessagingErrors.BotNotConfigured, "publicBaseUrl");
            }

            var set = await channel.SetWebhookAsync(new Uri(baseUrl, $"api/buildinghub/v1/{WebhookPath(settings.BotMessenger)}/{secret}"), cancellationToken);
            if (!set.Ok)
            {
                return await RefusedAsync(settings.Id, "set_webhook", set.Error, cancellationToken);
            }
        }

        settings.MarkBotConnected(name.Value, clock.GetUtcNow());
        audit.Record("platform.bot_connected", "PlatformSettings", settings.Id, new { UserName = name.Value, Delivery = site.Polling ? "Polling" : "Webhook" });
        await db.SaveAsync(cancellationToken);
        return Describe(settings);
    }

    /// <summary>True when <paramref name="secret"/> is the webhook's secret for <paramref name="messenger"/>; compared
    /// in constant time.</summary>
    public async Task<bool> IsWebhookAsync(Domain.Platform.Messenger messenger, string? secret, CancellationToken cancellationToken)
    {
        var settings = await db.PlatformSettings.AsNoTracking().SingleAsync(cancellationToken);
        var expected = secrets.Unprotect(settings.BotWebhookSecretProtected);
        return settings.BotMessenger == messenger && expected is not null && secret is not null
            && CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(expected), System.Text.Encoding.ASCII.GetBytes(secret));
    }

    /// <summary>Audits the refusal; the adapter's error holds the messenger's code and description, never the token.</summary>
    private async Task<Result<BotSettingsResponse>> RefusedAsync(long settingsId, string step, string? error, CancellationToken cancellationToken)
    {
        audit.Record("platform.bot_connect_failed", "PlatformSettings", settingsId, new { Step = step, Error = error });
        await db.SaveAsync(cancellationToken);
        return new DomainError(MessagingErrors.BotUnreachable);
    }

    private BotSettingsResponse Describe(Domain.Platform.PlatformSettings settings) => new(
        settings.BotConfigured,
        settings.BotProxyProtected is not null,
        settings.BotUserName,
        settings.BotLink,
        settings.BotConnectedAt,
        site.Polling ? BotDelivery.Polling : BotDelivery.Webhook,
        site.PublicBaseUrl is { Scheme: "https" });

    /// <summary>32 random bytes as hex: a path segment with no characters to escape.</summary>
    private static string NewSecret() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
}
