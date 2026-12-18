using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Tenancy;

/// <summary>Where an account stands in a building (ADR 0021 point 1).</summary>
public enum MembershipStatus
{
    /// <summary>The manager invited the person again after they declined or were removed; the building's invitations
    /// are shown to them once more.</summary>
    Invited,

    /// <summary>The account enters the building, with the roles its linked record, its management terms and its
    /// assignments give.</summary>
    Active,

    /// <summary>The person declined the building's invitation; its invitations stay hidden until the manager invites
    /// again.</summary>
    Declined,

    /// <summary>The manager recorded that the number no longer belongs to the person; access ended at once.</summary>
    Removed,
}

/// <summary>
/// An account's membership of a building (<c>Tenancy.Membership</c>, ADR 0021 point 1; R-0023 FR-7). Every user but
/// the administrator needs an <see cref="MembershipStatus.Active"/> membership to enter a building (owner's decision at
/// the start of step T.3a). One row per account and building. Building-owned: the building sees who its members are,
/// never their other buildings.
/// </summary>
public sealed class Membership : TrackedEntity, ITenantOwned
{
    private Membership()
    {
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long UserId { get; private set; }

    public MembershipStatus Status { get; private set; }

    public bool IsActive => Status == MembershipStatus.Active;

    public static Membership Start(long userId, MembershipStatus status) => new() { UserId = userId, Status = status };

    /// <summary>A merge of verified persons moved the membership to the surviving account (ADR 0021 point 9).</summary>
    public void MoveToUser(long userId) => UserId = userId;

    /// <summary>Changes the status; true when it changed.</summary>
    public bool MoveTo(MembershipStatus status)
    {
        if (Status == status)
        {
            return false;
        }

        Status = status;
        return true;
    }
}

public static class MembershipErrors
{
    /// <summary>The signed-in user has not verified their mobile yet (R-0023 AC-13, FR-11).</summary>
    public const string VerificationRequired = "tenancy.verification_required";

    /// <summary>The invitation is not open to this user: accepted, declined, withdrawn, or never theirs.</summary>
    public const string InvitationNotOpen = "tenancy.invitation_not_open";

    /// <summary>The record has no acceptance waiting for the manager's confirmation.</summary>
    public const string NothingToConfirm = "tenancy.nothing_to_confirm";

    /// <summary>The record cannot be an invitation: a company, without a mobile, without a role, or already linked.</summary>
    public const string NotInvitable = "tenancy.not_invitable";
}
