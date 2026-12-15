using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Application.Tenancy;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.People;

/// <summary>
/// A building's records as invitations, for its manager (ADR 0021 points 4 and 6; R-0023 FR-7, AC-6, AC-8, AC-9): the
/// invitation's status and the bot link to send, inviting again after a decline or a removal, confirming an acceptance
/// made under a different name, and recording that a number no longer belongs to the person. The manager never learns
/// whether anyone has verified a record's mobile from here (fault 4): an invitation nobody answered reads as open
/// either way.
/// </summary>
public sealed class PartyInvitations(IAppDb db, Memberships memberships, AuditLog audit, ITenantContext tenant)
{
    public async Task<Result<PartyInvitationResponse>> GetAsync(long partyId, CancellationToken cancellationToken)
    {
        var party = await db.Parties.AsNoTracking().SingleOrDefaultAsync(p => p.Id == partyId, cancellationToken);
        return party is null ? PeopleResults.NotFound : await DescribeAsync(party, cancellationToken);
    }

    /// <summary>Shows the building's invitations again to a person who declined them or was removed (AC-9).</summary>
    public Task<Result<PartyInvitationResponse>> InviteAgainAsync(long partyId, CancellationToken cancellationToken) =>
        db.InTransactionAsync<PartyInvitationResponse>(
            async token =>
            {
                var party = await db.Parties.AsNoTracking().SingleOrDefaultAsync(p => p.Id == partyId, token);
                if (party is null)
                {
                    return PeopleResults.NotFound;
                }

                if (!party.IsInvitable || party.PendingPersonId is not null || !(await memberships.RolesOfAsync([party.Id], token)).ContainsKey(party.Id))
                {
                    return new DomainError(MembershipErrors.NotInvitable);
                }

                var holder = await HolderAccountAsync(party.Mobile!, token);
                var membership = holder is null ? null : await memberships.FindAsync(holder.Value, token);
                if (membership?.Status is MembershipStatus.Declined or MembershipStatus.Removed)
                {
                    await memberships.SetAsync(holder!.Value, MembershipStatus.Invited, token);
                    audit.Record("tenancy.invited_again", nameof(BuildingParty), party.Id);
                    await db.SaveAsync(token);
                }

                return await DescribeAsync(party, token);
            },
            cancellationToken);

    /// <summary>Confirms an acceptance made under a name that differs from the recorded one: the record is linked and
    /// the person enters the building (AC-8).</summary>
    public Task<Result<PartyInvitationResponse>> ConfirmAsync(long partyId, CancellationToken cancellationToken) =>
        db.InTransactionAsync<PartyInvitationResponse>(
            async token =>
            {
                var party = await db.Parties.SingleOrDefaultAsync(p => p.Id == partyId, token);
                if (party is null)
                {
                    return PeopleResults.NotFound;
                }

                if (party.PendingPersonId is not { } personId)
                {
                    return new DomainError(MembershipErrors.NothingToConfirm);
                }

                var person = await db.VerifiedPersons.AsNoTracking().SingleAsync(p => p.Id == personId, token);
                party.Link(person.Id, person.FirstName, person.LastName, person.Mobile);
                await db.SaveAsync(token);
                if (person.UserAccountId is { } userId)
                {
                    await memberships.SetAsync(userId, MembershipStatus.Active, token);
                }

                audit.Record("tenancy.link_confirmed", nameof(BuildingParty), party.Id, new { PersonId = person.Id });
                await db.SaveAsync(token);
                return await DescribeAsync(party, token);
            },
            cancellationToken);

    /// <summary>"This number no longer belongs to this person" (ADR 0021 point 6, AC-6): the link, or an acceptance
    /// waiting for confirmation, ends at once with the membership of that person's account; the account's other
    /// buildings are untouched; the record keeps its name and tenures and becomes an invitation for the new number.</summary>
    public Task<Result<PartyInvitationResponse>> ReleaseNumberAsync(long partyId, ReleaseNumberRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return db.InTransactionAsync<PartyInvitationResponse>(
            async token =>
            {
                var party = await db.Parties.SingleOrDefaultAsync(p => p.Id == partyId, token);
                if (party is null)
                {
                    return PeopleResults.NotFound;
                }

                var before = party.Mobile;
                var personId = party.PersonId ?? party.PendingPersonId;
                var errors = party.ReleaseNumber(input.NewMobile);
                if (errors.Count > 0)
                {
                    return Result.Failure<PartyInvitationResponse>(errors);
                }

                await db.SaveAsync(token);
                var userId = personId is null
                    ? null
                    : await db.VerifiedPersons.AsNoTracking().Where(p => p.Id == personId).Select(p => p.UserAccountId).SingleOrDefaultAsync(token);
                if (userId is { } id && await memberships.FindAsync(id, token) is not null)
                {
                    await memberships.SetAsync(id, MembershipStatus.Removed, token);
                }

                audit.Record("parties.number_released", nameof(BuildingParty), party.Id, new
                {
                    Before = before is null ? null : AccountRules.MaskPhone(before),
                    After = party.Mobile is null ? null : AccountRules.MaskPhone(party.Mobile),
                    PersonId = personId,
                });
                await db.SaveAsync(token);
                return await DescribeAsync(party, token);
            },
            cancellationToken);
    }

    private async Task<long?> HolderAccountAsync(string mobile, CancellationToken token) =>
        await db.VerifiedPersons.AsNoTracking().Where(p => p.Mobile == mobile).Select(p => p.UserAccountId).SingleOrDefaultAsync(token);

    private async Task<PartyInvitationResponse> DescribeAsync(BuildingParty party, CancellationToken token)
    {
        if (party.PersonId is not null)
        {
            return new PartyInvitationResponse(party.Id, PartyInvitationStatus.Linked, null, null, null);
        }

        if (!party.IsInvitable || !(await memberships.RolesOfAsync([party.Id], token)).ContainsKey(party.Id))
        {
            return new PartyInvitationResponse(party.Id, PartyInvitationStatus.NotInvitable, null, null, null);
        }

        var link = await BotLinkAsync(token);
        if (party.PendingPersonId is { } pending)
        {
            var person = await db.VerifiedPersons.AsNoTracking().Where(p => p.Id == pending).Select(p => new { p.FirstName, p.LastName }).SingleAsync(token);
            return new PartyInvitationResponse(party.Id, PartyInvitationStatus.AwaitingConfirmation, link, person.FirstName, person.LastName);
        }

        var holder = await HolderAccountAsync(party.Mobile!, token);
        var status = (holder is null ? null : await db.Memberships.AsNoTracking().Where(m => m.UserId == holder).Select(m => (MembershipStatus?)m.Status).SingleOrDefaultAsync(token)) switch
        {
            MembershipStatus.Declined => PartyInvitationStatus.Declined,
            MembershipStatus.Removed => PartyInvitationStatus.Removed,
            _ => PartyInvitationStatus.Open,
        };
        return new PartyInvitationResponse(party.Id, status, link, null, null);
    }

    /// <summary>The platform bot's link with the building's route as its start parameter: a greeting hint only, never
    /// anything that identifies or authorizes (ADR 0021 point 4).</summary>
    private async Task<string?> BotLinkAsync(CancellationToken token)
    {
        var settings = await db.PlatformSettings.AsNoTracking().SingleOrDefaultAsync(token);
        return settings?.BotLink is not { } link ? null : tenant.Route is { } route ? $"{link}?start={route}" : link;
    }
}
