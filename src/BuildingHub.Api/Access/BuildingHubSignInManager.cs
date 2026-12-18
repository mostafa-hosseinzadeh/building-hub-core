using BuildingHub.Infrastructure.Access;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace BuildingHub.Api.Access;

/// <summary>Identity's sign-in manager, with a sign-in that replaces the password only: a one-time link from the
/// platform bot (R-0021 FR-15). An account with TOTP is left waiting for its code, as after a correct password, so the
/// link never skips the second factor (step T.3c).</summary>
public sealed class BuildingHubSignInManager(
    UserManager<UserAccount> userManager,
    IHttpContextAccessor contextAccessor,
    IUserClaimsPrincipalFactory<UserAccount> claimsFactory,
    IOptions<IdentityOptions> optionsAccessor,
    ILogger<SignInManager<UserAccount>> logger,
    IAuthenticationSchemeProvider schemes,
    IUserConfirmation<UserAccount> confirmation)
    : SignInManager<UserAccount>(userManager, contextAccessor, claimsFactory, optionsAccessor, logger, schemes, confirmation)
{
    public Task<SignInResult> SignInWithoutPasswordAsync(UserAccount user) =>
        SignInOrTwoFactorAsync(user, isPersistent: false, loginProvider: null, bypassTwoFactor: false);
}
