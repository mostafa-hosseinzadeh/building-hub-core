using BuildingHub.Domain.Access;
using Microsoft.AspNetCore.Authorization;

namespace BuildingHub.Api.Access;

/// <summary>Authorization policies (docs/security/README.md). Every endpoint names one (API-08).</summary>
internal static class Policies
{
    /// <summary>Signed in, even while TOTP enrolment is pending: only the session and enrolment endpoints use it.</summary>
    public const string SignedIn = "SignedIn";

    /// <summary>Signed in with TOTP enrolled where the roles require it. Data scopes still apply in the queries.</summary>
    public const string Authenticated = "Authenticated";

    /// <summary>Configuration: settings, apartments, users and roles (R-0004 FR-3). Never financial operations.</summary>
    public const string Administration = "Administration";

    /// <summary>The active manager's day-to-day work: people, tenures and occupancy (R-0002); money joins in M3.</summary>
    public const string Management = "Management";

    /// <summary>Reading what the active manager manages without a data scope: the manager and the auditor, who reads
    /// everything (R-0004 FR-6).</summary>
    public const string ManagementRead = "ManagementRead";

    /// <summary>Reads filtered by the user's data scope (R-0004 FR-4 to FR-6): the manager and the auditor see
    /// everything; past managers their terms; owners and residents their tenures.</summary>
    public const string ScopedRead = "ScopedRead";

    /// <summary>Invitation and reset codes and phone changes (R-0003 FR-2, FR-5, FR-9): the administrator, and the
    /// manager for accounts without a privileged role, a rule the use case checks.</summary>
    public const string AccountSupport = "AccountSupport";

    /// <summary>The roles each role policy accepts, in the order used to pick the acting role of audit events.</summary>
    private static readonly Dictionary<string, Role[]> RolesByPolicy = new(StringComparer.Ordinal)
    {
        [Administration] = [Role.Administrator],
        [Management] = [Role.Manager],
        [ManagementRead] = [Role.Manager, Role.Auditor],
        [ScopedRead] = [Role.Manager, Role.Auditor, Role.PastManager, Role.Owner, Role.Resident],
        [AccountSupport] = [Role.Administrator, Role.Manager],
    };

    public static AuthorizationOptions AddBuildingHubPolicies(this AuthorizationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var authenticated = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().AddRequirements(new TotpCompleteRequirement()).Build();
        options.AddPolicy(SignedIn, policy => policy.RequireAuthenticatedUser());
        options.AddPolicy(Authenticated, authenticated);
        foreach (var (name, roles) in RolesByPolicy)
        {
            options.AddPolicy(name, policy => policy.Combine(authenticated).RequireRole(roles.Select(r => r.ToString())));
        }

        // No fallback policy: it would also apply to static files and turn unknown API routes into 401s instead of 404s.
        // Every API endpoint names its policy instead, which the architecture test enforces (API-08).
        return options;
    }

    /// <summary>Requires <paramref name="policy"/>; for a role policy also records its roles as the endpoint's acting roles.</summary>
    public static TBuilder RequirePolicy<TBuilder>(this TBuilder builder, string policy)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.RequireAuthorization(policy);
        if (RolesByPolicy.TryGetValue(policy, out var roles))
        {
            builder.WithMetadata(new ActingRolesMetadata(roles));
        }

        return builder;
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
