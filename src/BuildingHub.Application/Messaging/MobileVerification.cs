using BuildingHub.Application.Access;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Messaging;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Identity;
using BuildingHub.Domain.Messaging;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Messaging;

/// <summary>
/// Whether a signed-in account must verify its mobile in the platform bot before it sees any building (ADR 0021 point
/// 2): an account with no verified person holding a mobile (the first administrator, accounts from M1, one whose number
/// moved), once the bot is set up. Without a bot nobody could verify, so nothing is required then (risk K31; the
/// administrator's manual verification stays). The connect link opens the bot for the signed-in account.
/// </summary>
public sealed class MobileVerification(IAppDb db, OneTimeLinks links)
{
    public async Task<bool> IsRequiredAsync(long userId, CancellationToken cancellationToken) =>
        await db.PlatformSettings.AsNoTracking().AnyAsync(s => s.BotTokenProtected != null, cancellationToken)
        && !await db.VerifiedPersons.AsNoTracking().AnyAsync(p => p.UserAccountId == userId && p.Mobile != null, cancellationToken);

    /// <summary>The bot's link when it is set up, for the site to show.</summary>
    public async Task<string?> BotLinkAsync(CancellationToken cancellationToken)
    {
        var settings = await db.PlatformSettings.AsNoTracking().SingleAsync(cancellationToken);
        return settings.BotConfigured ? settings.BotLink : null;
    }

    public async Task<Result<ConnectLinkResponse>> ConnectLinkAsync(long userId, CancellationToken cancellationToken)
    {
        var settings = await db.PlatformSettings.AsNoTracking().SingleAsync(cancellationToken);
        if (!settings.BotConfigured || settings.BotLink is null)
        {
            return new DomainError(MessagingErrors.BotNotConfigured);
        }

        if (!await IsRequiredAsync(userId, cancellationToken))
        {
            return new DomainError(IdentityErrors.AccountAlreadyVerified);
        }

        var (token, expiresAt) = await links.IssueAsync(userId, OneTimeLinkPurpose.Connect, cancellationToken);
        await db.SaveAsync(cancellationToken);
        return new ConnectLinkResponse($"{settings.BotLink}?start={PlatformBot.ConnectPrefix}{token}", expiresAt);
    }
}
