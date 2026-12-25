using BuildingHub.Application.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Infrastructure.Access;

public sealed class UserAccountService(UserManager<UserAccount> users, TimeProvider clock, BuildingHub.Application.Common.IAppDb db) : IUserAccounts
{
    public async Task<Result<long>> CreateAsync(NewAccount account, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        var errors = new List<DomainError>();
        var user = await BuildAsync(account.DisplayName, account.Phone, account.Email, account.UserName, errors, cancellationToken);
        ValidatePassword(account.Password, "password", errors);
        if (errors.Count > 0)
        {
            return Result.Failure<long>(errors);
        }

        Succeeded(await users.CreateAsync(user, account.Password));
        return user.Id;
    }

    public async Task<Result<long>> CreateVerifiedAsync(string displayName, string phone, CancellationToken cancellationToken)
    {
        var errors = new List<DomainError>();
        var user = await BuildAsync(displayName, phone, null, null, errors, cancellationToken, verified: true);
        if (errors.Count > 0)
        {
            return Result.Failure<long>(errors);
        }

        user.PhoneNumberConfirmed = true;
        Succeeded(await users.CreateAsync(user));
        return user.Id;
    }

    public async Task<AccountInfo?> FindAsync(long userId, CancellationToken cancellationToken) =>
        await users.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken) is { } user ? Describe(user) : null;

    public async Task<IReadOnlyDictionary<long, AccountInfo>> FindManyAsync(IReadOnlyCollection<long> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var found = await users.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToListAsync(cancellationToken);
        return found.ToDictionary(u => u.Id, Describe);
    }

    public async Task<AccountInfo?> FindByLoginAsync(string? login, CancellationToken cancellationToken) =>
        await FindUserByLoginAsync(users, login, cancellationToken) is { } user ? Describe(user) : null;

    public async Task<(IReadOnlyList<AccountInfo> Items, int Total)> ListAsync(string? search, int skip, int take, CancellationToken cancellationToken)
    {
        var query = users.Users.AsNoTracking();
        var term = PersianText.SearchPhrase(search);
        if (term.Length > 0)
        {
            var lower = term.ToLowerInvariant();
            var phone = AccountRules.NormalizePhone(term);
            // ToLower is translated to SQL LOWER; the culture overloads the analyzers ask for are not translatable.
#pragma warning disable CA1304, CA1311, CA1862
            query = query.Where(u => u.DisplayName.Replace(PersianText.HalfSpace, " ").ToLower().Contains(lower)
                || (u.UserName != null && u.UserName.Contains(lower))
                || (phone != null && u.PhoneNumber == phone));
#pragma warning restore CA1304, CA1311, CA1862
        }

        var total = await query.CountAsync(cancellationToken);
        var page = await query.OrderBy(u => u.DisplayName).ThenBy(u => u.Id).Skip(skip).Take(take).ToListAsync(cancellationToken);
        return ([.. page.Select(Describe)], total);
    }

    public async Task<Result<bool>> MarkVerifiedAsync(long userId, string phone, string displayName, CancellationToken cancellationToken)
    {
        var user = await users.Users.SingleAsync(u => u.Id == userId, cancellationToken);
        var errors = new List<DomainError>();
        var normalized = await CheckPhoneAsync(phone, userId, errors, cancellationToken, verified: true);
        var display = TextRules.RequiredText(displayName, AccountRules.DisplayNameMaxLength, "displayName", errors);
        if (errors.Count > 0)
        {
            return Result.Failure<bool>(errors);
        }

        user.PhoneNumber = normalized;
        user.PhoneNumberConfirmed = true;
        user.DisplayName = display;
        // A verification change ends the account's sessions (ADR 0021 point 11); the new stamp also saves the above.
        Succeeded(await users.UpdateSecurityStampAsync(user));
        return true;
    }

    public async Task ReleasePhoneAsync(long userId, CancellationToken cancellationToken)
    {
        var user = await users.Users.SingleAsync(u => u.Id == userId, cancellationToken);
        user.PhoneNumberConfirmed = false;
        Succeeded(await users.UpdateSecurityStampAsync(user));
    }

    public async Task<Result<bool>> SetPasswordAsync(long userId, string? password, string field, CancellationToken cancellationToken, bool throughBot = false)
    {
        var errors = new List<DomainError>();
        ValidatePassword(password, field, errors);
        if (errors.Count > 0)
        {
            return Result.Failure<bool>(errors);
        }

        var user = await users.Users.SingleAsync(u => u.Id == userId, cancellationToken);
        if (user.MergedIntoId is not null)
        {
            return new DomainError(AccessErrors.AccountMerged, field);
        }

        user.PasswordHash = users.PasswordHasher.HashPassword(user, password!);
        user.PasswordSetThroughBot = throughBot;
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        user.LastFailedLoginAt = null;
        // A new stamp ends the account's other sessions; it also saves the changes above.
        Succeeded(await users.UpdateSecurityStampAsync(user));
        return true;
    }

    public async Task<TotpCheck> CheckTotpAsync(long userId, string? code, CancellationToken cancellationToken)
    {
        var user = await users.Users.SingleAsync(u => u.Id == userId, cancellationToken);
        if (!user.TwoFactorEnabled)
        {
            return TotpCheck.NotEnabled;
        }

        if (user.MergedIntoId is not null || await users.IsLockedOutAsync(user))
        {
            return TotpCheck.LockedOut;
        }

        if (await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, AccountRules.NormalizeCode(code)))
        {
            Succeeded(await users.ResetAccessFailedCountAsync(user));
            return TotpCheck.Valid;
        }

        user.LastFailedLoginAt = clock.GetUtcNow();
        Succeeded(await users.AccessFailedAsync(user));
        return await users.IsLockedOutAsync(user) ? TotpCheck.LockedOut : TotpCheck.Invalid;
    }

    public async Task<bool> CountFailureAsync(long userId, CancellationToken cancellationToken)
    {
        var user = await users.Users.SingleAsync(u => u.Id == userId, cancellationToken);
        if (await users.IsLockedOutAsync(user))
        {
            return true;
        }

        // Failures count towards lockout only within the lockout window (R-0003 AC-4).
        var now = clock.GetUtcNow();
        if (user.LastFailedLoginAt < now - users.Options.Lockout.DefaultLockoutTimeSpan)
        {
            user.AccessFailedCount = 0;
        }

        user.LastFailedLoginAt = now;
        Succeeded(await users.AccessFailedAsync(user));
        return await users.IsLockedOutAsync(user);
    }

    public async Task<Result<bool>> MergeAsync(long mergedUserId, long keptUserId, string? phone, string displayName, CancellationToken cancellationToken)
    {
        var merged = await users.Users.SingleAsync(u => u.Id == mergedUserId, cancellationToken);
        merged.MergedIntoId = keptUserId;
        merged.PhoneNumberConfirmed = false;
        merged.PasswordHash = null;
        merged.TwoFactorEnabled = false;
        merged.LockoutEnabled = true;
        merged.LockoutEnd = DateTimeOffset.MaxValue;
        // The new stamp ends the merged account's sessions and saves the above, so the phone is free for the kept one.
        Succeeded(await users.UpdateSecurityStampAsync(merged));
        if (phone is not null)
        {
            return await MarkVerifiedAsync(keptUserId, phone, displayName, cancellationToken);
        }

        await InvalidateSessionsAsync(keptUserId, cancellationToken);
        return true;
    }

    public async Task SetBuildingLimitAsync(long userId, int? maxBuildings, CancellationToken cancellationToken)
    {
        var user = await users.Users.SingleAsync(u => u.Id == userId, cancellationToken);
        user.MaxBuildings = maxBuildings;
        Succeeded(await users.UpdateAsync(user));
    }

    public async Task InvalidateSessionsAsync(long userId, CancellationToken cancellationToken)
    {
        var user = await users.Users.SingleAsync(u => u.Id == userId, cancellationToken);
        Succeeded(await users.UpdateSecurityStampAsync(user));
    }

    /// <summary>Checks a password against the rules: length and the common-password list (ASVS V6).</summary>
    public static void ValidatePassword(string? password, string field, List<DomainError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        password ??= "";
        if (password.Length < AccountRules.PasswordMinLength)
        {
            errors.Add(new DomainError(AccessErrors.PasswordTooShort, field));
        }
        else if (password.Length > AccountRules.PasswordMaxLength)
        {
            errors.Add(new DomainError(TextRules.TooLong, field));
        }
        else if (CommonPasswordValidator.IsCommon(password))
        {
            errors.Add(new DomainError(AccessErrors.PasswordTooCommon, field));
        }
    }

    /// <summary>The account for a login: a phone number when it has no letters and reads as one, else a user name.</summary>
    public static async Task<UserAccount?> FindUserByLoginAsync(UserManager<UserAccount> users, string? login, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(users);
        var text = login?.Trim() ?? "";
        if (text.Length == 0)
        {
            return null;
        }

        var phone = AccountRules.NormalizePhone(text);
        if (phone is not null && !text.Any(char.IsAsciiLetter))
        {
            // After a number move two accounts may hold the phone: the one that verified it signs in with it (ADR 0021
            // point 7); the other signs in with its user name.
            return await users.Users.Where(u => u.PhoneNumber == phone).OrderByDescending(u => u.PhoneNumberConfirmed).FirstOrDefaultAsync(cancellationToken);
        }

        return await users.FindByNameAsync(text.ToLowerInvariant());
    }

    private async Task<UserAccount> BuildAsync(
        string? displayName,
        string? phone,
        string? email,
        string? userName,
        List<DomainError> errors,
        CancellationToken cancellationToken,
        bool verified = false)
    {
        var name = string.IsNullOrWhiteSpace(userName) ? null : userName.Trim().ToLowerInvariant();
        if (name is not null)
        {
            if (!AccountRules.IsValidUserName(name))
            {
                errors.Add(new DomainError(AccessErrors.InvalidFormat, "userName"));
            }
            else if (await users.FindByNameAsync(name) is not null)
            {
                errors.Add(new DomainError(AccessErrors.UserNameTaken, "userName"));
            }
        }

        var display = TextRules.RequiredText(displayName, AccountRules.DisplayNameMaxLength, "displayName", errors);
        var normalizedPhone = await CheckPhoneAsync(phone, null, errors, cancellationToken, verified);

        var mail = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        if (mail is not null && !AccountRules.IsPlausibleEmail(mail))
        {
            errors.Add(new DomainError(AccessErrors.InvalidFormat, "email"));
        }

        return new UserAccount
        {
            UserName = name,
            DisplayName = display,
            PhoneNumber = normalizedPhone,
            Email = mail,
            CreatedAt = clock.GetUtcNow(),
        };
    }

    /// <summary>A phone is taken when another account has it. Only a verification may take the phone of an account
    /// that lost it in a number move: one whose verified person no longer holds a mobile (ADR 0021 point 7).</summary>
    private async Task<string?> CheckPhoneAsync(
        string? phone,
        long? exceptUserId,
        List<DomainError> errors,
        CancellationToken cancellationToken,
        bool verified = false)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            errors.Add(new DomainError(TextRules.Required, "phone"));
            return null;
        }

        var normalized = AccountRules.NormalizePhone(phone);
        if (normalized is null)
        {
            errors.Add(new DomainError(AccessErrors.InvalidFormat, "phone"));
        }
        else if (await users.Users.AnyAsync(
            u => u.PhoneNumber == normalized && u.Id != exceptUserId
                && (u.PhoneNumberConfirmed || !verified || !db.VerifiedPersons.Any(p => p.UserAccountId == u.Id && p.Mobile == null)),
            cancellationToken))
        {
            errors.Add(new DomainError(AccessErrors.PhoneTaken, "phone"));
        }

        return normalized;
    }

    private AccountInfo Describe(UserAccount user) => new(
        user.Id,
        user.DisplayName,
        user.UserName,
        user.PhoneNumber ?? "",
        user.Email,
        user.PhoneNumberConfirmed,
        user.PasswordHash is not null,
        user.TwoFactorEnabled,
        user.LockoutEnd > clock.GetUtcNow(),
        user.LastSignInAt,
        user.MaxBuildings,
        user.MergedIntoId);

    private static void Succeeded(IdentityResult result)
    {
        // The checks before each call cover every rule configured in Identity; anything else is a bug, not user input.
        if (!result.Succeeded)
        {
            throw new InvalidOperationException("Identity refused the change: " + string.Join(", ", result.Errors.Select(e => e.Code)));
        }
    }
}
