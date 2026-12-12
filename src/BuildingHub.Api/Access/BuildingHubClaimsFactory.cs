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
        var identity = await base.GenerateClaimsAsync(user);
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
