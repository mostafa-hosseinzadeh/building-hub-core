using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;

namespace BuildingHub.Application.Access;

/// <summary>What the user gave to confirm <paramref name="Purpose"/> on <paramref name="TargetId"/>: a current TOTP code, or
/// the id of an approval given in the bot, which counts when both are there (R-0021 FR-16).</summary>
public sealed record SecondFactor(string? Code, long? ApprovalId, ApprovalPurpose Purpose, long? TargetId);

/// <summary>Asks the signed-in user for their second factor again before a sensitive action, such as closing a fiscal
/// year (R-0007 FR-7): a current TOTP code, or an approval in the bot. A wrong code counts as a failed sign-in and is
/// audited.</summary>
public sealed class TotpStepUp(IUserAccounts users, Approvals approvals, IAppDb db, IRequestContext request, ITenantContext tenant, AuditLog audit)
{
    /// <summary>Null when the user confirmed; otherwise a field error on <c>totpCode</c>, <c>access.approval_invalid</c> or
    /// <c>access.locked_out</c>. Call it outside a transaction: the failed attempt must stay counted, and an approval is
    /// used up even when the action is refused afterwards.</summary>
    public async Task<DomainError?> CheckAsync(SecondFactor factor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(factor);
        var userId = request.UserId!.Value;
        if (factor.ApprovalId is { } approvalId)
        {
            return request.SessionId is { } session
                ? await approvals.UseAsync(approvalId, new ApprovalBinding(userId, session, factor.Purpose, tenant.TenantId, factor.TargetId), cancellationToken)
                : new DomainError(AccessErrors.ApprovalInvalid);
        }

        if (string.IsNullOrWhiteSpace(factor.Code))
        {
            return new DomainError(TextRules.Required, "totpCode");
        }

        var check = await users.CheckTotpAsync(userId, factor.Code, cancellationToken);
        if (check == TotpCheck.Valid)
        {
            return null;
        }

        audit.Record("access.totp_failed", "UserAccount", userId, new { LockedOut = check == TotpCheck.LockedOut });
        await db.SaveAsync(cancellationToken);
        return check == TotpCheck.LockedOut ? new DomainError(ErrorCodes.LockedOut) : new DomainError(ErrorCodes.TotpInvalid, "totpCode");
    }
}
