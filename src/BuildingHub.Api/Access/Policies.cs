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

    /// <summary>The platform: accounts and administrator assignments (R-0004 FR-3). Never a building's data.</summary>
    public const string Administration = "Administration";

    /// <summary>A building's configuration: its settings, apartments and auditors, by its active manager (R-0004 FR-3,
    /// owner's decision 2026-12-14).</summary>
    public const string BuildingConfiguration = "BuildingConfiguration";

    /// <summary>The active manager's day-to-day work: people, tenures and occupancy (R-0002); money joins in M3.</summary>
    public const string Management = "Management";

    /// <summary>Reading what the active manager manages without a data scope: the manager, the auditor, who reads
    /// everything (R-0004 FR-6), and the administrator, who reads every building (R-0004 FR-3).</summary>
    public const string ManagementRead = "ManagementRead";

    /// <summary>Reads filtered by the user's data scope (R-0004 FR-4 to FR-6): the manager, the auditor and the
    /// administrator see everything; past managers their terms; owners and residents their tenures.</summary>
    public const string ScopedRead = "ScopedRead";

    /// <summary>The journal, the accounts and the fiscal years: whoever reads everything, and past managers, for whom the
    /// queries return the entries of their terms (R-0004 FR-4, AC-2). Owners and residents do not read the ledger.
    /// The managers' own payment details follow the same rule (R-0027 FR-9).</summary>
    public const string LedgerRead = "LedgerRead";

    /// <summary>Reset codes and the manual verification of a mobile (R-0003 FR-5, revised; R-0023 FR-11): the
    /// administrator, outside any building. Managers issue no codes and change no accounts (ADR 0021 point 8).</summary>
    public const string AccountSupport = "AccountSupport";

    /// <summary>The roles each role policy accepts, in the order used to pick the acting role of audit events.</summary>
    private static readonly Dictionary<string, Role[]> RolesByPolicy = new(StringComparer.Ordinal)
    {
        [Administration] = [Role.Administrator],
        [BuildingConfiguration] = [Role.Manager],
        [Management] = [Role.Manager],
        [ManagementRead] = [Role.Manager, Role.Auditor, Role.Administrator],
        [ScopedRead] = [Role.Manager, Role.Auditor, Role.PastManager, Role.Owner, Role.Resident, Role.Administrator],
        [LedgerRead] = [Role.Manager, Role.Auditor, Role.PastManager, Role.Administrator],
        [AccountSupport] = [Role.Administrator],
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
