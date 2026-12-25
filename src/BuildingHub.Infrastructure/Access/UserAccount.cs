using BuildingHub.Domain.Access;
using BuildingHub.Domain.Buildings;
using Microsoft.AspNetCore.Identity;

namespace BuildingHub.Infrastructure.Access;

/// <summary>A login account (ASP.NET Core Identity, table <c>"Access"."UserAccount"</c>). A verified person
/// (<c>Identity.Person.UserAccountId</c>) owns at most one account, and a building's records reach it through that person
/// (ADR 0021); the administrator's account need not belong to one. The phone number, in international form, is the main
/// identity (R-0003 FR-8); the user name is optional. An account without a password cannot sign in to the site until
/// a reset code sets one (FR-10).</summary>
public sealed class UserAccount : IdentityUser<long>
{
    public string DisplayName { get; set; } = "";

    /// <summary>When the last failed login happened; failures older than the lockout window are forgotten (R-0003 AC-4).</summary>
    public DateTimeOffset? LastFailedLoginAt { get; set; }

    /// <summary>The password was set with a reset link from the bot, and nobody signed in with the authenticator app since.
    /// Until then the bot cannot approve a sign-in too: the chat alone would open the account (R-0003 FR-11).</summary>
    public bool PasswordSetThroughBot { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the user last completed a sign-in, for the administrator's building list (R-0023 FR-9).</summary>
    public DateTimeOffset? LastSignInAt { get; set; }

    /// <summary>Display preferences (R-0003 FR-6); null follows the building's default.</summary>
    public UiLanguage? PreferredLanguage { get; set; }

    public CurrencyUnit? PreferredCurrencyUnit { get; set; }

    public DigitStyle? PreferredDigits { get; set; }

    public CalendarSystem? PreferredCalendar { get; set; }

    /// <summary>How many buildings this user may create; null follows the platform's limit (R-0023 FR-2; owner's
    /// decision at the start of step T.3c).</summary>
    public int? MaxBuildings { get; set; }

    /// <summary>The account this one was merged into (ADR 0021 point 9): locked, without password or TOTP, kept for
    /// the audit trail.</summary>
    public long? MergedIntoId { get; set; }
}
