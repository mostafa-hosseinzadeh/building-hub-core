using System.Security.Claims;
using BuildingHub.Application.Access;
using BuildingHub.Domain.Access;
using BuildingHub.Infrastructure.Access;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace BuildingHub.Api.Access;

/// <summary>Adds the user's current roles to the session. The security stamp validator calls it again every minute,
/// so role changes reach open sessions quickly.</summary>
internal sealed class BuildingHubClaimsFactory(UserManager<UserAccount> users, IOptions<IdentityOptions> options, UserRoles roles)
    : UserClaimsPrincipalFactory<UserAccount>(users, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(UserAccount user)
    {
        ArgumentNullException.ThrowIfNull(user);
        // The base class adds a name claim from the user name, which is optional here (R-0003 FR-8), so the claims it
        // adds are written out instead, with the phone number as the name when there is no user name.
        var identity = new ClaimsIdentity(
            IdentityConstants.ApplicationScheme,
            Options.ClaimsIdentity.UserNameClaimType,
            Options.ClaimsIdentity.RoleClaimType);
        identity.AddClaim(new Claim(Options.ClaimsIdentity.UserIdClaimType, await UserManager.GetUserIdAsync(user)));
        identity.AddClaim(new Claim(Options.ClaimsIdentity.UserNameClaimType, user.UserName ?? user.PhoneNumber ?? ""));
        if (user.Email is { } email)
        {
            identity.AddClaim(new Claim(Options.ClaimsIdentity.EmailClaimType, email));
        }

        // The security stamp validator compares this claim every minute; a changed stamp ends the session.
        identity.AddClaim(new Claim(Options.ClaimsIdentity.SecurityStampClaimType, await UserManager.GetSecurityStampAsync(user)));
        identity.AddClaims(await UserManager.GetClaimsAsync(user));
        identity.AddClaim(new Claim(AccessClaims.DisplayName, user.DisplayName));
        var held = await roles.GetAsync(user.Id, CancellationToken.None);
        foreach (var role in held)
        {
            identity.AddClaim(new Claim(Options.ClaimsIdentity.RoleClaimType, role.ToString()));
        }

        if (!user.TwoFactorEnabled && held.Any(RoleRules.RequiresTotp))
        {
            identity.AddClaim(new Claim(AccessClaims.Totp, AccessClaims.EnrolmentRequired));
        }

        return identity;
    }
}
