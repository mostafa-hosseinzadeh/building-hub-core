using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Identity;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using ContractRole = BuildingHub.Contracts.Access.Role;

namespace BuildingHub.Application.Tenancy;

/// <summary>
/// A verified person's invitations (ADR 0021 point 4; R-0023 FR-7, AC-8, AC-9). An invitation is a building's unlinked
/// Real record whose mobile is the person's verified one and which gives a role in the building. It is shown only to
/// the verified holder of that mobile, never to an account that has not verified, and not from a building where the
/// account is already a member, has declined, or was removed, until the manager invites again. Accepting links the
/// record and makes the membership active; when the recorded and verified names differ, the acceptance waits for the
/// manager's confirmation (fault 3). Read across buildings on purpose: the person sees only records holding their own
/// verified mobile, with the building's name and route and the name the building recorded.
/// </summary>
public sealed class Invitations(IAppDb db, Memberships memberships, AuditLog audit, TenantScope tenant)
{
    private static readonly MembershipStatus[] Closed = [MembershipStatus.Active, MembershipStatus.Declined, MembershipStatus.Removed];

    public async Task<Result<IReadOnlyList<InvitationItem>>> ListAsync(long userId, CancellationToken cancellationToken)
    {
        var person = await PersonOfAsync(userId, cancellationToken);
        return person is null
            ? new DomainError(MembershipErrors.VerificationRequired)
            : Result.Success(await OpenAsync(person, userId, null, cancellationToken));
    }

    public async Task<Result<AcceptInvitationResponse>> AcceptAsync(long userId, long partyId, CancellationToken cancellationToken)
    {
        var person = await PersonOfAsync(userId, cancellationToken);
        if (person is null)
        {
            return new DomainError(MembershipErrors.VerificationRequired);
        }

        var invitation = (await OpenAsync(person, userId, partyId, cancellationToken)).SingleOrDefault();
        if (invitation is null || invitation.State != InvitationState.Open)
        {
            return new DomainError(MembershipErrors.InvitationNotOpen);
        }

        return await db.InTransactionAsync<AcceptInvitationResponse>(
            async token =>
            {
                await EnterAsync(partyId, token);
                var party = await db.Parties.SingleAsync(p => p.Id == partyId, token);
                var same = PersonNames.Same(party.FirstName, party.LastName, person.FirstName, person.LastName);
                if (same)
                {
                    party.Link(person.Id, person.FirstName, person.LastName, person.Mobile);
                    await db.SaveAsync(token);
                    await memberships.SetAsync(userId, MembershipStatus.Active, token);
                }
                else
                {
                    party.AwaitConfirmation(person.Id);
                    await db.SaveAsync(token);
                    if (await memberships.FindAsync(userId, token) is null)
                    {
                        await memberships.SetAsync(userId, MembershipStatus.Invited, token);
                    }
                }

                var outcome = same ? AcceptOutcome.Joined : AcceptOutcome.AwaitingConfirmation;
                audit.Record("tenancy.invitation_accepted", nameof(BuildingParty), partyId, new { PersonId = person.Id, Outcome = outcome.ToString() }, userId);
                await db.SaveAsync(token);
                return new AcceptInvitationResponse(outcome, invitation.Route);
            },
            cancellationToken);
    }

    public async Task<Result<bool>> DeclineAsync(long userId, long partyId, CancellationToken cancellationToken)
    {
        var person = await PersonOfAsync(userId, cancellationToken);
        if (person is null)
        {
            return new DomainError(MembershipErrors.VerificationRequired);
        }

        var invitation = (await OpenAsync(person, userId, partyId, cancellationToken)).SingleOrDefault();
        if (invitation is null || invitation.State != InvitationState.Open)
        {
            return new DomainError(MembershipErrors.InvitationNotOpen);
        }

        return await db.InTransactionAsync<bool>(
            async token =>
            {
                await EnterAsync(partyId, token);
                await memberships.SetAsync(userId, MembershipStatus.Declined, token);
                audit.Record("tenancy.invitation_declined", nameof(BuildingParty), partyId, new { PersonId = person.Id }, userId);
                await db.SaveAsync(token);
                return true;
            },
            cancellationToken);
    }

    private Task<VerifiedPerson?> PersonOfAsync(long userId, CancellationToken cancellationToken) =>
        db.VerifiedPersons.AsNoTracking().SingleOrDefaultAsync(p => p.UserAccountId == userId, cancellationToken);

    /// <summary>Records the event in the platform's chain first, then enters the record's building, so the use case's
    /// own events join the building's chain (ADR 0021 point 10).</summary>
    private async Task EnterAsync(long partyId, CancellationToken token)
    {
        var target = await db.Parties.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.Id == partyId)
            .Join(db.Tenants, p => p.TenantId, t => t.Id, (p, t) => new { t.Id, t.Route })
            .SingleAsync(token);
        if (tenant.TenantId is null)
        {
            audit.Record("tenancy.invitation_answered", nameof(Tenant), target.Id, new { PartyId = partyId });
            await db.SaveAsync(token);
        }

        tenant.Enter(target.Id, target.Route);
    }

    /// <summary>The open invitations of the person, or the one of <paramref name="partyId"/>.</summary>
    private async Task<IReadOnlyList<InvitationItem>> OpenAsync(VerifiedPerson person, long userId, long? partyId, CancellationToken cancellationToken)
    {
        // A person whose number moved holds no verified mobile, so no record invites them (ADR 0021 point 7). Without
        // this check, comparing with a null mobile would match the records that have none.
        if (person.Mobile is null)
        {
            return [];
        }

        var closed = db.Memberships.IgnoreQueryFilters().Where(m => m.UserId == userId && Closed.Contains(m.Status)).Select(m => m.TenantId);
        var linked = db.Parties.IgnoreQueryFilters().Where(p => p.PersonId == person.Id).Select(p => p.TenantId);
        var query = db.Parties.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.Kind == PartyKind.Real && p.PersonId == null && p.Mobile == person.Mobile
                && (p.PendingPersonId == null || p.PendingPersonId == person.Id)
                && !closed.Contains(p.TenantId) && !linked.Contains(p.TenantId));
        if (partyId is not null)
        {
            query = query.Where(p => p.Id == partyId);
        }

        var candidates = await (from p in query
                                join t in db.Tenants.AsNoTracking() on p.TenantId equals t.Id
                                join b in db.Buildings.IgnoreQueryFilters().AsNoTracking() on t.Id equals b.TenantId
                                where t.Status != TenantStatus.Archived
                                orderby b.Name, p.Id
                                select new { p.Id, p.TenantId, p.FirstName, p.LastName, p.PendingPersonId, t.Route, b.Name })
            .ToListAsync(cancellationToken);
        var roles = await memberships.RolesOfAsync([.. candidates.Select(c => c.Id)], cancellationToken);

        // While an acceptance waits for the manager, the building's other records stay out of the list.
        var waiting = candidates.Where(c => c.PendingPersonId is not null).Select(c => c.TenantId).ToHashSet();
        return [.. candidates
            .Where(c => roles.ContainsKey(c.Id) && (c.PendingPersonId is not null || !waiting.Contains(c.TenantId)))
            .Select(c => new InvitationItem(
                c.Id,
                c.Route,
                c.Name,
                [.. roles[c.Id].Select(r => Enum.Parse<ContractRole>(r.ToString()))],
                c.FirstName ?? "",
                c.LastName ?? "",
                c.PendingPersonId is null ? InvitationState.Open : InvitationState.AwaitingConfirmation))];
    }
}
