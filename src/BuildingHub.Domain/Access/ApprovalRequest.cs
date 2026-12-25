using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Access;

/// <summary>What an approval in the bot is for (R-0021 FR-16): a sign-in, or one action of the site that otherwise asks
/// for a TOTP code.</summary>
public enum ApprovalPurpose
{
    SignIn,
    CloseFiscalYear,
    ReopenFiscalYear,
    ConfirmOpeningBalances,
    CorrectOpeningBalances,
    AddBankAccount,
    UpdateBankAccount,
    ReplaceBankAccount,
    AddPaymentDetail,
    UpdatePaymentDetail,
    MakeDefaultPaymentDetail,
    DeletePaymentDetail,
    MergeParties,
}

public enum ApprovalStatus
{
    /// <summary>Sent to the chat and not answered.</summary>
    Pending,

    Approved,

    /// <summary>Rejected in the chat, or answered with a wrong number.</summary>
    Rejected,

    /// <summary>Replaced by a newer request, or never reached the chat.</summary>
    Revoked,

    /// <summary>Its approval signed the user in or confirmed the action; it does nothing more.</summary>
    Used,
}

/// <summary>The one thing an approval is good for: this purpose, in this session of the browser, on this target of this
/// building. <see cref="SessionId"/> is of the signed-in session, or of the sign-in waiting for its second step.</summary>
public sealed record ApprovalBinding(long UserId, Guid SessionId, ApprovalPurpose Purpose, long? TenantId = null, long? TargetId = null);

/// <summary>
/// A request to approve a sign-in or an action in the user's linked chat instead of entering a TOTP code
/// (<c>Access.ApprovalRequest</c>, central; R-0003 FR-11, R-0021 FR-16). Answered once, by the chat it was sent to, within
/// five minutes, and used once, for its <see cref="ApprovalBinding"/> only. A user has one open request at most.
/// </summary>
public sealed class ApprovalRequest : TrackedEntity
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    /// <summary>How long the page has to use an answer given in the last moment.</summary>
    public static readonly TimeSpan UseWithin = TimeSpan.FromMinutes(1);

    /// <summary>At most this many requests of one user within <see cref="LimitWindow"/>, so nobody is worn down into
    /// approving one.</summary>
    public const int Limit = 5;

    public static readonly TimeSpan LimitWindow = TimeSpan.FromMinutes(15);

    private ApprovalRequest()
    {
    }

    public long UserId { get; private set; }

    public Guid SessionId { get; private set; }

    public ApprovalPurpose Purpose { get; private set; }

    /// <summary>The building of the action; null for a sign-in.</summary>
    public long? TenantId { get; private set; }

    /// <summary>The record the action changes, when there is one.</summary>
    public long? TargetId { get; private set; }

    /// <summary>The linked chat it was sent to; no other may answer it.</summary>
    public long MessengerAccountId { get; private set; }

    /// <summary>The number the sign-in page shows, to be picked in the chat; null for an action.</summary>
    public int? Number { get; private set; }

    public ApprovalStatus Status { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? AnsweredAt { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    public static ApprovalRequest Create(ApprovalBinding binding, long messengerAccountId, int? number, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(binding);
        if (binding.Purpose == ApprovalPurpose.SignIn != number is not null)
        {
            throw new ArgumentException("A sign-in, and only a sign-in, has a number to pick.", nameof(number));
        }

        return new ApprovalRequest
        {
            UserId = binding.UserId,
            SessionId = binding.SessionId,
            Purpose = binding.Purpose,
            TenantId = binding.TenantId,
            TargetId = binding.TargetId,
            MessengerAccountId = messengerAccountId,
            Number = number,
            ExpiresAt = now + Lifetime,
        };
    }

    public bool CanBeAnswered(DateTimeOffset now) => Status == ApprovalStatus.Pending && now < ExpiresAt;

    /// <summary>Whether its approval still waits to be used.</summary>
    public bool IsApproved(DateTimeOffset now) =>
        Status == ApprovalStatus.Approved && (now < ExpiresAt || now < AnsweredAt + UseWithin);

    public bool CanBeUsedFor(ApprovalBinding binding, DateTimeOffset now) =>
        IsApproved(now) && binding == new ApprovalBinding(UserId, SessionId, Purpose, TenantId, TargetId);

    /// <summary>Records the answer from the chat; the caller checked <see cref="CanBeAnswered"/>.</summary>
    public void Answer(bool approved, DateTimeOffset now)
    {
        Status = approved ? ApprovalStatus.Approved : ApprovalStatus.Rejected;
        AnsweredAt = now;
    }

    public void Use(DateTimeOffset now)
    {
        Status = ApprovalStatus.Used;
        UsedAt = now;
    }

    public void Revoke() => Status = ApprovalStatus.Revoked;
}
