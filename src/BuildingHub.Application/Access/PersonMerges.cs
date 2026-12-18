using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Application.Messaging;
using BuildingHub.Application.Tenancy;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Messaging;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Identity;
using BuildingHub.Domain.Messaging;
using BuildingHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using DomainMergeStatus = BuildingHub.Domain.Identity.PersonMergeStatus;

namespace BuildingHub.Application.Access;

/// <summary>
/// Merges of two verified persons (ADR 0021 point 9; step T.3c). The old account, signed in on the site, asks for a
/// merge link; the person opens it in the chat verified as their new person and confirms there, which proves both in
/// one session; the administrator approves or refuses. On approval the old person and account survive: the account
/// keeps its credentials and roles and takes the new mobile; the new person's records, memberships, management terms,
/// role assignments and messenger links move to it, and the new person and their account are kept, locked (owner's
/// decisions at the start of step T.3c). Every step is audited in the platform chain, and the approval also in the
/// chain of each building involved (ADR 0021 point 10).
/// </summary>
public sealed class PersonMerges(
    IAppDb db,
    IUserAccounts users,
    OneTimeLinks links,
    AuditLog audit,
    TenantScope tenant,
    TimeProvider clock)
{
    /// <summary>A merge link for the signed-in old account, opening the platform bot.</summary>
    public async Task<Result<ConnectLinkResponse>> LinkAsync(long userId, CancellationToken cancellationToken)
    {
        var settings = await db.PlatformSettings.AsNoTracking().SingleAsync(cancellationToken);
        if (!settings.BotConfigured || settings.BotLink is null)
        {
            return new DomainError(MessagingErrors.BotNotConfigured);
        }

        if (!await db.VerifiedPersons.AsNoTracking().AnyAsync(p => p.UserAccountId == userId && p.MergedIntoId == null, cancellationToken))
        {
            return new DomainError(IdentityErrors.NothingToMerge);
        }

        var (token, expiresAt) = await links.IssueAsync(userId, OneTimeLinkPurpose.Merge, cancellationToken);
        await db.SaveAsync(cancellationToken);
        return new ConnectLinkResponse($"{settings.BotLink}?start={PlatformBot.MergePrefix}{token}", expiresAt);
    }

    /// <summary>The person confirmed in the bot that <paramref name="oldUserId"/>'s person and
    /// <paramref name="newPersonId"/> are them. A second confirmation of the same pair is the same request.</summary>
    public Task<Result<long>> RequestAsync(long oldUserId, long newPersonId, CancellationToken cancellationToken) =>
        db.InTransactionAsync<long>(
            async token =>
            {
                var kept = await db.VerifiedPersons.SingleOrDefaultAsync(p => p.UserAccountId == oldUserId && p.MergedIntoId == null, token);
                var merged = await db.VerifiedPersons.SingleOrDefaultAsync(p => p.Id == newPersonId && p.MergedIntoId == null, token);
                if (kept is null || merged?.UserAccountId is null || kept.Id == merged.Id)
                {
                    return new DomainError(IdentityErrors.MergeNotOpen);
                }

                var open = await db.PersonMerges.FirstOrDefaultAsync(
                    m => m.Status == DomainMergeStatus.Pending && m.KeptPersonId == kept.Id && m.MergedPersonId == merged.Id, token);
                if (open is not null)
                {
                    return open.Id;
                }

                var merge = PersonMerge.Request(kept.Id, merged.Id, oldUserId, clock.GetUtcNow());
                db.PersonMerges.Add(merge);
                await db.SaveAsync(token);
                audit.Record("identity.merge_requested", nameof(PersonMerge), merge.Id, new
                {
                    merge.KeptPersonId,
                    merge.MergedPersonId,
                    KeptUserId = oldUserId,
                    MergedUserId = merged.UserAccountId,
                }, merged.UserAccountId);
                await db.SaveAsync(token);
                return merge.Id;
            },
            cancellationToken);

    public async Task<IReadOnlyList<PersonMergeItem>> ListAsync(Contracts.Access.PersonMergeStatus? status, CancellationToken cancellationToken)
    {
        var query = db.PersonMerges.AsNoTracking();
        if (status is { } wanted)
        {
            var domain = (DomainMergeStatus)(int)wanted;
            query = query.Where(m => m.Status == domain);
        }

        var merges = await query.OrderByDescending(m => m.RequestedAt).ThenByDescending(m => m.Id).Take(200).ToListAsync(cancellationToken);
        var personIds = merges.SelectMany(m => new[] { m.KeptPersonId, m.MergedPersonId }).Distinct().ToList();
        var persons = await db.VerifiedPersons.AsNoTracking().Where(p => personIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, cancellationToken);
        var accounts = await users.FindManyAsync([.. persons.Values.Where(p => p.UserAccountId is not null).Select(p => p.UserAccountId!.Value)], cancellationToken);
        var sides = new Dictionary<long, MergeSide>();
        foreach (var person in persons.Values)
        {
            var account = person.UserAccountId is { } id && accounts.TryGetValue(id, out var found) ? found : null;
            var buildings = await PersonBuildings.OfAsync(db, person.Id, person.UserAccountId, cancellationToken);
            sides[person.Id] = new MergeSide(person.Id, person.DisplayName, person.Mobile, person.UserAccountId, account?.UserName, buildings.Count);
        }

        return [.. merges.Select(m => new PersonMergeItem(
            m.Id,
            (Contracts.Access.PersonMergeStatus)(int)m.Status,
            m.RequestedAt,
            sides[m.KeptPersonId],
            sides[m.MergedPersonId],
            m.DecidedAt))];
    }

    public Task<Result<bool>> RefuseAsync(long mergeId, long administratorId, CancellationToken cancellationToken) =>
        db.InTransactionAsync<bool>(
            async token =>
            {
                var merge = await db.PersonMerges.SingleOrDefaultAsync(m => m.Id == mergeId, token);
                if (merge is null || !merge.IsPending)
                {
                    return new DomainError(IdentityErrors.MergeNotOpen);
                }

                var now = clock.GetUtcNow();
                merge.Decide(false, administratorId, now);
                audit.Record("identity.merge_refused", nameof(PersonMerge), merge.Id, new { merge.KeptPersonId, merge.MergedPersonId });
                await NotifyAsync(merge.MergedPersonId, BotText.For(null)["MergeRefused"], now, token);
                await db.SaveAsync(token);
                return true;
            },
            cancellationToken);

    public Task<Result<bool>> ApproveAsync(long mergeId, long administratorId, CancellationToken cancellationToken) =>
        db.InTransactionAsync<bool>(token => ApproveInTransactionAsync(mergeId, administratorId, token), cancellationToken);

    private async Task<Result<bool>> ApproveInTransactionAsync(long mergeId, long administratorId, CancellationToken token)
    {
        var merge = await db.PersonMerges.SingleOrDefaultAsync(m => m.Id == mergeId, token);
        if (merge is null || !merge.IsPending)
        {
            return new DomainError(IdentityErrors.MergeNotOpen);
        }

        var kept = await db.VerifiedPersons.SingleAsync(p => p.Id == merge.KeptPersonId, token);
        var merged = await db.VerifiedPersons.SingleAsync(p => p.Id == merge.MergedPersonId, token);
        if (kept.MergedIntoId is not null || merged.MergedIntoId is not null || kept.UserAccountId is not { } keptUser || merged.UserAccountId is not { } mergedUser)
        {
            return new DomainError(IdentityErrors.MergeNotOpen);
        }

        var now = clock.GetUtcNow();
        var buildings = (await PersonBuildings.OfAsync(db, kept.Id, keptUser, token))
            .Union(await PersonBuildings.OfAsync(db, merged.Id, mergedUser, token)).Order().ToList();
        merge.Decide(true, administratorId, now);

        // The mobile moves in two saves: the verified mobile is unique, and so is a confirmed account phone.
        var mobile = merged.Mobile ?? kept.Mobile;
        merged.MergeInto(kept.Id, now);
        await db.SaveAsync(token);
        if (mobile is not null && kept.Mobile != mobile)
        {
            kept.VerifyMobile(mobile, now, merged.Method);
        }

        var moved = await MoveMessengerLinksAsync(kept, merged, now, token);
        await db.SaveAsync(token);
        var accounts = await users.MergeAsync(mergedUser, keptUser, mobile, kept.DisplayName, token);
        if (!accounts.IsSuccess)
        {
            return Result.Failure<bool>(accounts.Errors);
        }

        await links.RevokeAllAsync(mergedUser, token);
        foreach (var role in await db.RoleAssignments.Where(r => r.UserId == mergedUser && r.TenantId == null).ToListAsync(token))
        {
            role.MoveToUser(keptUser);
        }

        var changes = new
        {
            merge.KeptPersonId,
            merge.MergedPersonId,
            KeptUserId = keptUser,
            MergedUserId = mergedUser,
            Mobile = AccountRules.MaskPhone(mobile),
            MessengerLinks = moved,
            Buildings = buildings.Count,
        };
        audit.Record("identity.persons_merged", nameof(PersonMerge), merge.Id, changes);
        await db.SaveAsync(token);

        foreach (var building in buildings)
        {
            using (tenant.Visit(building))
            {
                var (relinked, unlinked) = await MoveBuildingAsync(kept, merged, keptUser, mergedUser, token);
                audit.Record("identity.persons_merged", nameof(PersonMerge), merge.Id, new
                {
                    merge.KeptPersonId,
                    merge.MergedPersonId,
                    KeptUserId = keptUser,
                    MergedUserId = mergedUser,
                    RecordsRelinked = relinked,
                    RecordsUnlinked = unlinked,
                });
                await db.SaveAsync(token);
            }
        }

        var keptAccount = await users.FindAsync(keptUser, token);
        await NotifyAsync(kept.Id, BotText.For(null).Format("MergeApproved", keptAccount?.UserName ?? kept.DisplayName), now, token);
        await db.SaveAsync(token);
        return true;
    }

    /// <summary>The merged person's open messenger links end and start again for the kept person, so the chat that
    /// confirmed acts for the surviving account; the kept person's open links on the same messengers end.</summary>
    private async Task<int> MoveMessengerLinksAsync(VerifiedPerson kept, VerifiedPerson merged, DateTimeOffset now, CancellationToken token)
    {
        var open = await db.MessengerAccounts.Where(a => (a.PersonId == merged.Id || a.PersonId == kept.Id) && a.EndedAt == null).ToListAsync(token);
        var moving = open.Where(a => a.PersonId == merged.Id).ToList();
        foreach (var link in open.Where(a => a.PersonId == merged.Id || moving.Any(m => m.Messenger == a.Messenger)))
        {
            link.End(now);
        }

        await db.SaveAsync(token);
        foreach (var link in moving)
        {
            db.MessengerAccounts.Add(MessengerAccount.Link(link.Messenger, link.ProviderUserId, link.ChatId, kept.Id, kept.Mobile ?? link.VerifiedMobile, now));
        }

        return moving.Count;
    }

    /// <summary>In the building being visited: records linked to the merged person link to the kept one, unless the
    /// kept person is linked there already, when the duplicate record is unlinked for the manager to merge (ADR 0021
    /// point 9); memberships, management terms and the building's role assignments move to the kept account.</summary>
    private async Task<(int Relinked, int Unlinked)> MoveBuildingAsync(VerifiedPerson kept, VerifiedPerson merged, long keptUser, long mergedUser, CancellationToken token)
    {
        var parties = await db.Parties.Where(p => p.PersonId == kept.Id || p.PersonId == merged.Id || p.PendingPersonId == kept.Id || p.PendingPersonId == merged.Id).ToListAsync(token);
        var keptLinked = parties.Any(p => p.PersonId == kept.Id);
        var keptPending = parties.Any(p => p.PendingPersonId == kept.Id);
        var relinked = 0;
        var unlinked = 0;
        foreach (var party in parties.Where(p => p.PersonId == merged.Id))
        {
            if (keptLinked)
            {
                party.Unlink();
                unlinked++;
            }
            else
            {
                party.Link(kept.Id, kept.FirstName, kept.LastName, kept.Mobile);
                keptLinked = true;
                relinked++;
            }
        }

        foreach (var party in parties.Where(p => p.PendingPersonId == merged.Id))
        {
            if (keptLinked || keptPending)
            {
                party.ClearPending();
            }
            else
            {
                party.AwaitConfirmation(kept.Id);
                keptPending = true;
            }
        }

        var memberships = await db.Memberships.Where(m => m.UserId == keptUser || m.UserId == mergedUser).ToListAsync(token);
        var mine = memberships.SingleOrDefault(m => m.UserId == keptUser);
        if (memberships.SingleOrDefault(m => m.UserId == mergedUser) is { } theirs)
        {
            if (mine is null)
            {
                theirs.MoveToUser(keptUser);
            }
            else
            {
                if (Rank(theirs.Status) > Rank(mine.Status))
                {
                    mine.MoveTo(theirs.Status);
                }

                db.Memberships.Remove(theirs);
            }
        }

        foreach (var term in await db.ManagementTerms.Where(t => t.UserId == mergedUser).ToListAsync(token))
        {
            term.MoveToUser(keptUser);
        }

        foreach (var role in await db.RoleAssignments.Where(r => r.UserId == mergedUser && r.TenantId != null).ToListAsync(token))
        {
            role.MoveToUser(keptUser);
        }

        return (relinked, unlinked);
    }

    /// <summary>Which of two memberships of one building the surviving account keeps: entering beats being invited,
    /// which beats having declined or been removed.</summary>
    private static int Rank(MembershipStatus status) => status switch
    {
        MembershipStatus.Active => 3,
        MembershipStatus.Invited => 2,
        MembershipStatus.Declined => 1,
        _ => 0,
    };

    private async Task NotifyAsync(long personId, string text, DateTimeOffset now, CancellationToken token)
    {
        foreach (var link in await db.MessengerAccounts.Where(a => a.PersonId == personId && a.EndedAt == null).ToListAsync(token))
        {
            db.OutboundMessages.Add(OutboundMessage.Queue(link.Messenger, link.ChatId, text, now));
        }
    }
}
