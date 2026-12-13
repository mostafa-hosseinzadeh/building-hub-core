using Microsoft.AspNetCore.Authorization;

namespace BuildingHub.Api.Access;

/// <summary>Authorization policies (docs/security/README.md). Every endpoint names one (API-08).</summary>
internal static class Policies
{
    /// <summary>Signed in, even while TOTP enrolment is pending: only the session and enrolment endpoints use it.</summary>
    public const string SignedIn = "SignedIn";

    /// <summary>Signed in with TOTP enrolled where the roles require it. Data scopes still apply in the queries.</summary>
    public const string Authenticated = "Authenticated";

    public static AuthorizationOptions AddBuildingHubPolicies(this AuthorizationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var authenticated = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().AddRequirements(new TotpCompleteRequirement()).Build();
        options.AddPolicy(SignedIn, policy => policy.RequireAuthenticatedUser());
        options.AddPolicy(Authenticated, authenticated);
        // No fallback policy: it would also apply to static files and turn unknown API routes into 401s instead of 404s.
        // Every API endpoint names its policy instead, which the architecture test enforces (API-08).
        return options;
    }
}

/// <summary>Fails while a privileged user has not enrolled TOTP (R-0003 AC-1).</summary>
internal sealed class TotpCompleteRequirement : AuthorizationHandler<TotpCompleteRequirement>, IAuthorizationRequirement
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, TotpCompleteRequirement requirement)
    {
        if (!context.User.HasClaim(AccessClaims.Totp, AccessClaims.EnrolmentRequired))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
