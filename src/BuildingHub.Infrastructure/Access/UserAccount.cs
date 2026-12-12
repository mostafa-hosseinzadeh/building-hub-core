using Microsoft.AspNetCore.Identity;

namespace BuildingHub.Infrastructure.Access;

/// <summary>A login account (ASP.NET Core Identity, table <c>"Access"."UserAccount"</c>). People link to an account
/// through <c>People.Person.UserAccountId</c>; administrators and auditors need not be people.</summary>
public sealed class UserAccount : IdentityUser<long>
{
    public string DisplayName { get; set; } = "";

    /// <summary>When the last failed login happened; failures older than the lockout window are forgotten (R-0003 AC-4).</summary>
    public DateTimeOffset? LastFailedLoginAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
