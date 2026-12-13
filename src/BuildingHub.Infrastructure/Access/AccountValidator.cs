using BuildingHub.Domain.Access;
using Microsoft.AspNetCore.Identity;

namespace BuildingHub.Infrastructure.Access;

/// <summary>Replaces Identity's user validator, which requires a user name: here the phone number is the main identity
/// and the user name is optional (R-0003 FR-8). The use cases check the same rules first and report them by field;
/// this is the last line, so no code path stores an account without a phone number.</summary>
public sealed class AccountValidator : IUserValidator<UserAccount>
{
    public async Task<IdentityResult> ValidateAsync(UserManager<UserAccount> manager, UserAccount user)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(user);
        var errors = new List<IdentityError>();
        if (user.PhoneNumber is null || AccountRules.NormalizePhone(user.PhoneNumber) != user.PhoneNumber)
        {
            errors.Add(new IdentityError { Code = AccessErrors.InvalidFormat, Description = "The phone number is missing or not in international form." });
        }

        if (user.UserName is not null)
        {
            if (!AccountRules.IsValidUserName(user.UserName))
            {
                errors.Add(new IdentityError { Code = AccessErrors.InvalidFormat, Description = "The user name is not valid." });
            }
            else if (await manager.FindByNameAsync(user.UserName) is { } other && other.Id != user.Id)
            {
                errors.Add(new IdentityError { Code = AccessErrors.UserNameTaken, Description = "The user name is taken." });
            }
        }

        return errors.Count == 0 ? IdentityResult.Success : IdentityResult.Failed([.. errors]);
    }
}
