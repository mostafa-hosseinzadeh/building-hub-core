using System.Security.Claims;
using BuildingHub.Infrastructure.Access;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace BuildingHub.Api.Access;

/// <summary>A sign-in whose first step is done and that waits for its second factor. <paramref name="Id"/> is its own, and
/// <paramref name="ByPassword"/> is false when a link from the bot was the first step.</summary>
public sealed record SignInStep(UserAccount User, Guid Id, bool ByPassword)
{
    /// <summary>Whether an approval in the bot may be the second factor: only when the bot was not the first one too
    /// (R-0003 FR-11, R-0021 AC-14).</summary>
    public bool Approvable => ByPassword && !User.PasswordSetThroughBot;
}

/// <summary>Identity's sign-in manager, with a sign-in that replaces the password only: a one-time link from the
/// platform bot (R-0021 FR-15). An account with TOTP is left waiting for its code, as after a correct password, so the
/// link never skips the second factor (step T.3c). An approval in the bot finishes a sign-in that began with a password
/// (R-0021 FR-16).</summary>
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
    private const string ByPasswordItem = "bh.by_password";

    public Task<SignInResult> SignInWithoutPasswordAsync(UserAccount user) =>
        SignInOrTwoFactorAsync(user, isPersistent: false, loginProvider: null, bypassTwoFactor: false);

    public override Task<SignInResult> PasswordSignInAsync(UserAccount user, string password, bool isPersistent, bool lockoutOnFailure)
    {
        Context.Items[ByPasswordItem] = true;
        return base.PasswordSignInAsync(user, password, isPersistent, lockoutOnFailure);
    }

    /// <summary>Gives the cookie of the waiting sign-in its id, and marks one that began with a password.</summary>
    internal static Task OnStepStarting(CookieSigningInContext context)
    {
        context.Properties.Items.TryAdd(AccessSetup.SessionIdItem, Guid.NewGuid().ToString("N"));
        if (context.HttpContext.Items.ContainsKey(ByPasswordItem))
        {
            context.Properties.Items[ByPasswordItem] = "1";
        }

        return Task.CompletedTask;
    }

    /// <summary>The sign-in of this browser that waits for its second step, or null.</summary>
    public async Task<SignInStep?> GetStepAsync()
    {
        var cookie = await Context.AuthenticateAsync(IdentityConstants.TwoFactorUserIdScheme);
        return RequestContext.SessionIdOf(cookie.Properties) is { } id && await GetTwoFactorAuthenticationUserAsync() is { } user
            ? new SignInStep(user, id, cookie.Properties!.Items.ContainsKey(ByPasswordItem))
            : null;
    }

    /// <summary>Lets the waiting sign-in last <paramref name="time"/> from now, with the same id.</summary>
    public async Task ExtendStepAsync(SignInStep step, TimeSpan time)
    {
        ArgumentNullException.ThrowIfNull(step);
        var cookie = await Context.AuthenticateAsync(IdentityConstants.TwoFactorUserIdScheme);
        var now = Context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        var properties = new AuthenticationProperties(new Dictionary<string, string?>(cookie.Properties!.Items)) { IssuedUtc = now, ExpiresUtc = now + time };
        await Context.SignInAsync(IdentityConstants.TwoFactorUserIdScheme, cookie.Principal!, properties);
    }

    public Task EndStepAsync() => Context.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);

    /// <summary>Finishes the sign-in as a right code would; the caller checked and used the approval.</summary>
    public async Task SignInWithApprovalAsync(SignInStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        await ResetLockout(step.User);
        await EndStepAsync();
        await SignInWithClaimsAsync(step.User, isPersistent: false, [new Claim("amr", "mfa")]);
    }
}
