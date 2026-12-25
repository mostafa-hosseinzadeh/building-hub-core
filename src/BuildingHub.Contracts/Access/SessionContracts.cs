using System.Text.Json.Serialization;

namespace BuildingHub.Contracts.Access;

/// <summary>The first login step. <c>Login</c> is the user name or the phone number.</summary>
public sealed record LoginRequest(string Login, string Password);

[JsonConverter(typeof(JsonStringEnumConverter<LoginOutcome>))]
public enum LoginOutcome
{
    /// <summary>Signed in; the session is complete.</summary>
    SignedIn,

    /// <summary>The password was right; the TOTP code must follow (<c>POST access/session/totp</c>).</summary>
    TotpRequired,

    /// <summary>Signed in, but a privileged user must enrol TOTP before anything else (R-0003 AC-1).</summary>
    TotpEnrolmentRequired,
}

/// <summary>The outcome of a login step. <paramref name="ApprovalInBot"/>, with <see cref="LoginOutcome.TotpRequired"/>, says
/// whether the user may approve this sign-in in the bot instead of entering a code (R-0021 FR-16): not after a sign-in link
/// from the bot, nor with a password set through the bot.</summary>
public sealed record LoginResponse(LoginOutcome Outcome, bool ApprovalInBot = false);

/// <summary>The second login step: either the current authenticator code or one unused recovery code.</summary>
public sealed record TotpLoginRequest(string? Code, string? RecoveryCode);

/// <summary>The current session. <paramref name="AntiforgeryToken"/> goes in the <c>X-CSRF</c> header of every POST;
/// it changes when the user signs in or out, so the client reads the session again after both.
/// <paramref name="Preferences"/> is null when signed out. <paramref name="PasswordResetByEmail"/> says whether
/// "forgot password" can send an email; when false, the page explains that a manager or administrator can issue a
/// reset code (R-0003 AC-2). <paramref name="Roles"/> are the platform roles (the administrator);
/// <paramref name="Buildings"/> lists the buildings the user holds a role in, whose roles come from
/// <c>GET buildings/{route}/access/session</c> (ADR 0020). <paramref name="VerificationRequired"/> is true for a
/// signed-in account whose mobile is not verified while the platform bot is set up: it enters no building until it
/// verifies in the bot (ADR 0021 point 2), through <c>POST access/account/connect-link</c> or the
/// <paramref name="BotLink"/>. <paramref name="ApprovalInBot"/> says whether the user may approve actions in the bot
/// instead of entering a TOTP code (R-0021 FR-16).</summary>
public sealed record SessionResponse(
    bool IsAuthenticated,
    long? UserId,
    string? DisplayName,
    IReadOnlyList<Role> Roles,
    IReadOnlyList<SessionBuilding> Buildings,
    bool TotpEnrolmentRequired,
    bool SetupRequired,
    string AntiforgeryToken,
    UserPreferences? Preferences,
    bool PasswordResetByEmail,
    bool VerificationRequired = false,
    string? BotLink = null,
    bool ApprovalInBot = false);

/// <summary>A building the user belongs to, for the building switcher (R-0023 FR-8). <c>Route</c> is null until its
/// manager sets it (<c>POST access/buildings/{id}/route</c>).</summary>
public sealed record SessionBuilding(long Id, string? Route, string Name, Tenancy.BuildingStatus Status);

/// <summary>The signed-in user in one building: the building's route and name, and the user's roles there.
/// <c>ReadOnly</c> is true when the building is archived, or when the user reads it as the administrator without a role
/// in it (R-0023 FR-5, FR-10): every change is then refused with <c>tenancy.building_read_only</c>. <c>Subscription</c>
/// is the subscription banner, or null when there is nothing to show (R-0026 FR-6 to FR-8). A suspended building is
/// read-only too until <c>ReadOnlyUntil</c>, and <c>StatusReason</c> says why it was suspended (R-0023 FR-10); after
/// that its members get <c>tenancy.building_suspended</c>, whose problem carries the same <c>reason</c>.
/// <c>MaxFileSize</c> is the largest file the building's records take, in bytes (R-0017 FR-1).</summary>
public sealed record BuildingSessionResponse(
    string Route,
    string Name,
    IReadOnlyList<Role> Roles,
    Tenancy.BuildingStatus Status,
    bool ReadOnly,
    Billing.SubscriptionNotice? Subscription = null,
    string? StatusReason = null,
    DateTimeOffset? ReadOnlyUntil = null,
    long MaxFileSize = Files.FileLimits.DefaultMaxSize);

/// <summary>TOTP enrolment data. <c>SharedKey</c> is the secret in groups of four, for typing into an authenticator app
/// by hand; <c>AuthenticatorUri</c> is the <c>otpauth://</c> link, which on a phone opens the authenticator app
/// directly; <c>QrCodeSvg</c> is the same link as an SVG QR code, for scanning from another screen.</summary>
public sealed record TotpSetupResponse(string SharedKey, string AuthenticatorUri, string QrCodeSvg);

public sealed record TotpEnableRequest(string Code);

/// <summary>One-time recovery codes, shown once; each replaces one TOTP code if the phone is lost.</summary>
public sealed record TotpEnableResponse(IReadOnlyList<string> RecoveryCodes);
