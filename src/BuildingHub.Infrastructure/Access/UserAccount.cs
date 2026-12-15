using BuildingHub.Domain.Access;
using BuildingHub.Domain.Buildings;
using Microsoft.AspNetCore.Identity;

namespace BuildingHub.Infrastructure.Access;

/// <summary>A login account (ASP.NET Core Identity, table <c>"Access"."UserAccount"</c>). People link to an account
/// through <c>People.BuildingParty.UserAccountId</c>; administrators and auditors need not be people. The phone number, in
/// international form, is the main identity (R-0003 FR-8); the user name is optional. An account without a password
/// cannot sign in to the site until it accepts an invitation or reset code (FR-10).</summary>
public sealed class UserAccount : IdentityUser<long>
{
    public string DisplayName { get; set; } = "";

    /// <summary>When the last failed login happened; failures older than the lockout window are forgotten (R-0003 AC-4).</summary>
    public DateTimeOffset? LastFailedLoginAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the user last completed a sign-in, for the administrator's building list (R-0023 FR-9).</summary>
    public DateTimeOffset? LastSignInAt { get; set; }

    /// <summary>Display preferences (R-0003 FR-6); null follows the building's default.</summary>
    public UiLanguage? PreferredLanguage { get; set; }

    public CurrencyUnit? PreferredCurrencyUnit { get; set; }

    public DigitStyle? PreferredDigits { get; set; }

    public CalendarSystem? PreferredCalendar { get; set; }
}
