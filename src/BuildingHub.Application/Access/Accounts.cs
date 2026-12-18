using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Common;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using Microsoft.EntityFrameworkCore;
using AccessCodePurpose = BuildingHub.Domain.Access.AccessCodePurpose;

namespace BuildingHub.Application.Access;

/// <summary>
/// Accounts as the administrator handles them (R-0003 FR-5, FR-10, revised by ADR 0021 point 8): the list, and reset
/// codes, which the administrator shows once and passes on in person. Accounts are created by verification (the bot in
/// step T.3b, or the administrator's manual verification), never by hand; managers issue no codes and change no
/// accounts, and a verified mobile changes only by verifying the new one.
/// </summary>
public sealed class Accounts(
    IAppDb db,
    IUserAccounts users,
    UserRoles roles,
    AuditLog audit,
    TimeProvider clock)
{
    public const int SearchMaxLength = 100;

    public async Task<Result<PagedList<UserSummary>>> ListAsync(string? search, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var parsed = ListQuery.Parse(null, null, page, pageSize);
        if (!parsed.IsSuccess)
        {
            return Result.Failure<PagedList<UserSummary>>(parsed.Errors);
        }

        if (search?.Trim().Length > SearchMaxLength)
        {
            return new DomainError(TextRules.TooLong, "search");
        }

        var list = parsed.Value;
        var (items, total) = await users.ListAsync(search, list.Skip, list.PageSize, cancellationToken);
        var summaries = new List<UserSummary>(items.Count);
        foreach (var item in items)
        {
            summaries.Add(await SummarizeAsync(item, cancellationToken));
        }

        return new PagedList<UserSummary>(summaries, list.Page, list.PageSize, total);
    }

    public async Task<Result<UserSummary>> GetAsync(long id, CancellationToken cancellationToken) =>
        await users.FindAsync(id, cancellationToken) is { } account
            ? await SummarizeAsync(account, cancellationToken)
            : NotFound;

    /// <summary>Sets the account's own limit on buildings it may create, or clears it to follow the platform's
    /// (R-0023 FR-2; owner's decision at the start of step T.3c). Audited.</summary>
    public async Task<Result<UserSummary>> SetBuildingLimitAsync(long userId, int? maxBuildings, CancellationToken cancellationToken)
    {
        if (maxBuildings is < 0 or > Domain.Platform.PlatformSettings.MaxBuildingsLimit)
        {
            return new DomainError(TextRules.InvalidFormat, "maxBuildings");
        }

        if (await users.FindAsync(userId, cancellationToken) is null)
        {
            return NotFound;
        }

        audit.Record("access.building_limit_set", "UserAccount", userId, new { MaxBuildings = maxBuildings });
        // Saves the audit event with the account.
        await users.SetBuildingLimitAsync(userId, maxBuildings, cancellationToken);
        return await SummarizeAsync((await users.FindAsync(userId, cancellationToken))!, cancellationToken);
    }

    /// <summary>Issues a new reset code; earlier open codes stop working (R-0003 FR-5, revised: the administrator
    /// only, ADR 0021 point 8). An account without a password sets its first one with it (FR-10).</summary>
    public async Task<Result<IssuedCodeResponse>> IssueResetCodeAsync(long userId, CancellationToken cancellationToken) =>
        await users.FindAsync(userId, cancellationToken) is null
            ? NotFound
            : await db.InTransactionAsync(token => IssueAsync(userId, AccessCodePurpose.PasswordReset, token), cancellationToken);

    /// <summary>Sets a password with a reset code (anonymous). A wrong login and a wrong code get the
    /// same answer; an expired code is named only to someone who has it (R-0003 AC-3).</summary>
    public async Task<Result<bool>> RedeemCodeAsync(RedeemCodeRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var account = await users.FindByLoginAsync(input.Login, cancellationToken);
        var codes = account is null
            ? []
            : await db.AccessCodes.AsNoTracking().Where(c => c.UserId == account.Id && c.UsedAt == null && c.RevokedAt == null).ToListAsync(cancellationToken);
        var match = codes.FirstOrDefault(c => c.Matches(input.Code));
        if (match is null)
        {
            audit.Record("access.code_failed", "UserAccount", account?.Id, null, account?.Id);
            await db.SaveAsync(cancellationToken);
            return new DomainError(AccessErrors.CodeInvalid);
        }

        if (match.IsExpired(clock.GetUtcNow()))
        {
            audit.Record("access.code_expired", nameof(AccessCode), match.Id, new { Purpose = match.Purpose.ToString() }, account!.Id);
            await db.SaveAsync(cancellationToken);
            return new DomainError(AccessErrors.ResetCodeExpired);
        }

        return await db.InTransactionAsync<bool>(
            async token =>
            {
                var code = await db.AccessCodes.SingleAsync(c => c.Id == match.Id, token);
                if (!code.IsOpen)
                {
                    return new DomainError(AccessErrors.CodeInvalid);
                }

                var set = await users.SetPasswordAsync(code.UserId, input.NewPassword, "newPassword", token);
                if (!set.IsSuccess)
                {
                    return set;
                }

                code.Use(clock.GetUtcNow());
                audit.Record("access.code_redeemed", nameof(AccessCode), code.Id, new { Purpose = code.Purpose.ToString() }, code.UserId);
                await db.SaveAsync(token);
                return true;
            },
            cancellationToken);
    }

    private static DomainError NotFound => new(Contracts.Errors.ErrorCodes.NotFound);

    private async Task<Result<IssuedCodeResponse>> IssueAsync(long userId, AccessCodePurpose purpose, CancellationToken token)
    {
        var now = clock.GetUtcNow();
        foreach (var open in await db.AccessCodes.Where(c => c.UserId == userId && c.UsedAt == null && c.RevokedAt == null).ToListAsync(token))
        {
            open.Revoke(now);
        }

        var (code, text) = AccessCode.Issue(userId, purpose, now);
        db.AccessCodes.Add(code);
        await db.SaveAsync(token);
        audit.Record("access.code_issued", nameof(AccessCode), code.Id, new { UserId = userId, Purpose = purpose.ToString(), code.ExpiresAt });
        await db.SaveAsync(token);
        return new IssuedCodeResponse(userId, Enum.Parse<Contracts.Access.AccessCodePurpose>(purpose.ToString()), text, code.ExpiresAt);
    }

    private async Task<UserSummary> SummarizeAsync(AccountInfo account, CancellationToken cancellationToken)
    {
        var personId = await db.VerifiedPersons.AsNoTracking().Where(v => v.UserAccountId == account.Id).Select(v => (long?)v.Id).SingleOrDefaultAsync(cancellationToken);
        var held = (await roles.GetPlatformAsync(account.Id, cancellationToken)).Concat(await roles.GetAsync(account.Id, cancellationToken)).Distinct().Order();
        return new UserSummary(
            account.Id,
            account.DisplayName,
            account.UserName,
            account.Phone,
            account.Email,
            account.HasPassword,
            account.TotpEnabled,
            account.IsLockedOut,
            personId,
            [.. held.Select(r => Enum.Parse<Contracts.Access.Role>(r.ToString()))],
            account.MaxBuildings,
            account.MergedIntoId);
    }
}
