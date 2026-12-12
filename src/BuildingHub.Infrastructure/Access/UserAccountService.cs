using BuildingHub.Application.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Infrastructure.Access;

public sealed class UserAccountService(UserManager<UserAccount> users, TimeProvider clock) : IUserAccounts
{
    public async Task<Result<long>> CreateAsync(NewAccount account, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        var errors = new List<DomainError>();

        var userName = account.UserName?.Trim().ToLowerInvariant() ?? "";
        if (userName.Length == 0)
        {
            errors.Add(new DomainError(TextRules.Required, "userName"));
        }
        else if (!AccountRules.IsValidUserName(userName))
        {
            errors.Add(new DomainError(AccessErrors.InvalidFormat, "userName"));
        }
        else if (await users.FindByNameAsync(userName) is not null)
        {
            errors.Add(new DomainError(AccessErrors.UserNameTaken, "userName"));
        }

        var displayName = TextRules.RequiredText(account.DisplayName, AccountRules.DisplayNameMaxLength, "displayName", errors);

        string? phone = null;
        if (!string.IsNullOrWhiteSpace(account.Phone))
        {
            phone = AccountRules.NormalizePhone(account.Phone);
            if (phone is null)
            {
                errors.Add(new DomainError(AccessErrors.InvalidFormat, "phone"));
            }
            else if (await users.Users.AnyAsync(u => u.PhoneNumber == phone, cancellationToken))
            {
                errors.Add(new DomainError(AccessErrors.PhoneTaken, "phone"));
            }
        }

        var email = string.IsNullOrWhiteSpace(account.Email) ? null : account.Email.Trim();
        if (email is not null && !AccountRules.IsPlausibleEmail(email))
        {
            errors.Add(new DomainError(AccessErrors.InvalidFormat, "email"));
        }

        var password = account.Password ?? "";
        if (password.Length < AccountRules.PasswordMinLength)
        {
            errors.Add(new DomainError(AccessErrors.PasswordTooShort, "password"));
        }
        else if (password.Length > AccountRules.PasswordMaxLength)
        {
            errors.Add(new DomainError(TextRules.TooLong, "password"));
        }
        else if (CommonPasswordValidator.IsCommon(password))
        {
            errors.Add(new DomainError(AccessErrors.PasswordTooCommon, "password"));
        }

        if (errors.Count > 0)
        {
            return Result.Failure<long>(errors);
        }

        var user = new UserAccount
        {
            UserName = userName,
            DisplayName = displayName,
            PhoneNumber = phone,
            Email = email,
            CreatedAt = clock.GetUtcNow(),
        };
        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            // The checks above cover every rule configured in Identity; anything else is a bug, not user input.
            throw new InvalidOperationException("Identity refused the account: " + string.Join(", ", created.Errors.Select(e => e.Code)));
        }

        return user.Id;
    }
}
