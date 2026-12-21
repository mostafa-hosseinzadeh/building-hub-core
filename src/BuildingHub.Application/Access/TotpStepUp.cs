using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Domain.Common;

namespace BuildingHub.Application.Access;

/// <summary>Asks the signed-in user for a current TOTP code again before a sensitive action, such as closing a fiscal
/// year (R-0007 FR-7). A wrong code counts as a failed sign-in and is audited.</summary>
public sealed class TotpStepUp(IUserAccounts users, IAppDb db, IRequestContext request, AuditLog audit)
{
    /// <summary>Null when the code is right; otherwise a field error on <c>totpCode</c>, or
    /// <c>access.locked_out</c>. Call it outside a transaction: the failed attempt must stay counted.</summary>
    public async Task<DomainError?> CheckAsync(string? code, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return new DomainError(TextRules.Required, "totpCode");
        }

        var userId = request.UserId!.Value;
        var check = await users.CheckTotpAsync(userId, code, cancellationToken);
        if (check == TotpCheck.Valid)
        {
            return null;
        }

        audit.Record("access.totp_failed", "UserAccount", userId, new { LockedOut = check == TotpCheck.LockedOut });
        await db.SaveAsync(cancellationToken);
        return check == TotpCheck.LockedOut ? new DomainError(ErrorCodes.LockedOut) : new DomainError(ErrorCodes.TotpInvalid, "totpCode");
    }
}
