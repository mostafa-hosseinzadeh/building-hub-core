using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Common;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using Microsoft.EntityFrameworkCore;
using AccessCodePurpose = BuildingHub.Domain.Access.AccessCodePurpose;
using Role = BuildingHub.Domain.Access.Role;

namespace BuildingHub.Application.Access;

/// <summary>
/// Accounts as the administrator and the manager handle them (R-0003 FR-2, FR-5, FR-8 to FR-10): new accounts with an
/// invitation code, reset codes, and phone number changes. An account holding a privileged role (administrator,
/// manager, incoming manager, auditor) is handled by an administrator only (FR-9), so a manager can never take over
/// another privileged account. Codes are shown once to the person issuing them, who passes them on in person.
/// </summary>
public sealed class Accounts(
    IAppDb db,
    IUserAccounts users,
    UserRoles roles,
    AuditLog audit,
    IRequestContext request,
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

    /// <summary>Creates an account without a password and returns its invitation code (administrator).</summary>
    public async Task<Result<IssuedCodeResponse>> CreateAsync(CreateUserRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return await db.InTransactionAsync<IssuedCodeResponse>(
            async token =>
            {
                var created = await users.CreateWithoutPasswordAsync(input, token);
                if (!created.IsSuccess)
                {
                    return Result.Failure<IssuedCodeResponse>(created.Errors);
                }

                audit.Record("access.account_created", "UserAccount", created.Value, new { HasEmail = input.Email is not null, HasUserName = input.UserName is not null });
                return await IssueAsync(created.Value, AccessCodePurpose.Invitation, token);
            },
            cancellationToken);
    }

    /// <summary>Creates the account of a recorded person, with the person's name, phone and email, links it and returns
    /// its invitation code (manager, R-0003 FR-2). The person must have a phone number, the account's identity.</summary>
    public Task<Result<IssuedCodeResponse>> InvitePersonAsync(long personId, CancellationToken cancellationToken) =>
        db.InTransactionAsync<IssuedCodeResponse>(
            async token =>
            {
                var person = await db.Persons.SingleOrDefaultAsync(p => p.Id == personId, token);
                if (person is null)
                {
                    return NotFound;
                }

                if (person.UserAccountId is not null)
                {
                    return new DomainError(AccessErrors.PersonHasAccount);
                }

                var created = await users.CreateWithoutPasswordAsync(new CreateUserRequest(person.DisplayName, person.Phone ?? "", person.Email, null), token);
                if (!created.IsSuccess)
                {
                    // Only the phone can fail: the name and email were checked when the person was saved.
                    return Result.Failure<IssuedCodeResponse>(created.Errors);
                }

                person.LinkAccount(created.Value);
                await db.SaveAsync(token);
                audit.Record("access.account_created", "UserAccount", created.Value, new { PersonId = person.Id, HasEmail = person.Email is not null });
                return await IssueAsync(created.Value, AccessCodePurpose.Invitation, token);
            },
            cancellationToken);

    /// <summary>Issues a new invitation (accounts without a password) or reset code; earlier open codes stop working.</summary>
    public async Task<Result<IssuedCodeResponse>> IssueCodeAsync(long userId, AccessCodePurpose purpose, CancellationToken cancellationToken)
    {
        var account = await users.FindAsync(userId, cancellationToken);
        if (account is null)
        {
            return NotFound;
        }

        if (await RefuseUnlessAllowedAsync(userId, cancellationToken) is { } refused)
        {
            return refused;
        }

        if (purpose == AccessCodePurpose.Invitation && account.HasPassword)
        {
            return new DomainError(AccessErrors.AccountAlreadyActive);
        }

        return await db.InTransactionAsync(token => IssueAsync(userId, purpose, token), cancellationToken);
    }

    /// <summary>Changes the phone number of an account, and of the person linked to it (R-0003 FR-9). The audit event
    /// keeps the last four digits of both numbers.</summary>
    public async Task<Result<UserSummary>> ChangePhoneAsync(long userId, ChangePhoneRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var account = await users.FindAsync(userId, cancellationToken);
        if (account is null)
        {
            return NotFound;
        }

        if (await RefuseUnlessAllowedAsync(userId, cancellationToken) is { } refused)
        {
            return refused;
        }

        return await db.InTransactionAsync<UserSummary>(
            async token =>
            {
                var changed = await users.ChangePhoneAsync(userId, input.Phone, token);
                if (!changed.IsSuccess)
                {
                    return Result.Failure<UserSummary>(changed.Errors);
                }

                if (changed.Value != account.Phone)
                {
                    var person = await db.Persons.SingleOrDefaultAsync(p => p.UserAccountId == userId, token);
                    _ = person?.Change(person.DisplayName, changed.Value, person.Email);
                    audit.Record("access.phone_changed", "UserAccount", userId, new
                    {
                        Before = AccountRules.MaskPhone(account.Phone),
                        After = AccountRules.MaskPhone(changed.Value),
                        PersonId = person?.Id,
                    });
                    await db.SaveAsync(token);
                }

                return await SummarizeAsync((await users.FindAsync(userId, token))!, token);
            },
            cancellationToken);
    }

    /// <summary>Sets a password with an invitation or reset code (anonymous). A wrong login and a wrong code get the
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
            return new DomainError(match.Purpose == AccessCodePurpose.Invitation ? AccessErrors.InvitationExpired : AccessErrors.ResetCodeExpired);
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

    /// <summary>Refuses a non-administrator acting on an account with a privileged role (R-0003 FR-9).</summary>
    private async Task<DomainError?> RefuseUnlessAllowedAsync(long userId, CancellationToken cancellationToken)
    {
        if (request.Roles.Contains(Role.Administrator))
        {
            return null;
        }

        var held = await roles.GetAsync(userId, cancellationToken);
        return held.Any(RoleRules.RequiresTotp) ? new DomainError(AccessErrors.AdministratorOnly) : null;
    }

    private async Task<UserSummary> SummarizeAsync(AccountInfo account, CancellationToken cancellationToken)
    {
        var personId = await db.Persons.AsNoTracking().Where(p => p.UserAccountId == account.Id).Select(p => (long?)p.Id).SingleOrDefaultAsync(cancellationToken);
        var held = await roles.GetAsync(account.Id, cancellationToken);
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
            [.. held.Select(r => Enum.Parse<Contracts.Access.Role>(r.ToString()))]);
    }
}
