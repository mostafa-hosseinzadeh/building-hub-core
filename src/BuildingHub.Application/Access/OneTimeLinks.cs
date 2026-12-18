using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Access;

/// <summary>
/// One-time sign-in, reset and connect links (R-0021 FR-15; ADR 0021 points 2, 7 and 8). Issuing revokes the account's
/// open links of the same purpose; using one marks it used in the same save, so two uses of one link cannot both
/// succeed (the second finds it used, or loses the concurrency check on the row). Every issue and use is audited in
/// the platform chain, without the token.
/// </summary>
public sealed class OneTimeLinks(IAppDb db, AuditLog audit, TimeProvider clock)
{
    /// <summary>Adds a link for <paramref name="userId"/> to the unit of work and returns its token. The caller saves.</summary>
    public async Task<(string Token, DateTimeOffset ExpiresAt)> IssueAsync(long userId, OneTimeLinkPurpose purpose, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        foreach (var open in await db.OneTimeLinks.Where(l => l.UserId == userId && l.Purpose == purpose && l.UsedAt == null && l.RevokedAt == null).ToListAsync(cancellationToken))
        {
            open.Revoke(now);
        }

        var (link, token) = OneTimeLink.Issue(userId, purpose, now);
        db.OneTimeLinks.Add(link);
        audit.Record("access.link_issued", nameof(OneTimeLink), null, new { Purpose = purpose.ToString() }, userId);
        return (token, link.ExpiresAt);
    }

    /// <summary>Uses the link and returns its account; the caller saves with its own change. Unknown, used, revoked
    /// and expired links all give <see cref="OneTimeLinkErrors.Invalid"/>.</summary>
    public async Task<Result<long>> UseAsync(string? token, OneTimeLinkPurpose purpose, CancellationToken cancellationToken)
    {
        var hash = OneTimeLink.HashOf(token);
        var link = hash is null ? null : await db.OneTimeLinks.SingleOrDefaultAsync(l => l.TokenHash == hash && l.Purpose == purpose, cancellationToken);
        var now = clock.GetUtcNow();
        if (link is null || !link.CanBeUsed(now))
        {
            audit.Record("access.link_refused", nameof(OneTimeLink), link?.Id, new { Purpose = purpose.ToString(), Known = link is not null }, link?.UserId);
            await db.SaveAsync(cancellationToken);
            return new DomainError(OneTimeLinkErrors.Invalid);
        }

        link.Use(now);
        audit.Record("access.link_used", nameof(OneTimeLink), link.Id, new { Purpose = purpose.ToString() }, link.UserId);
        return link.UserId;
    }

    /// <summary>Revokes every open link of the account (a number move, ADR 0021 point 7). The caller saves.</summary>
    public async Task RevokeAllAsync(long userId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        foreach (var open in await db.OneTimeLinks.Where(l => l.UserId == userId && l.UsedAt == null && l.RevokedAt == null).ToListAsync(cancellationToken))
        {
            open.Revoke(now);
        }
    }
}
