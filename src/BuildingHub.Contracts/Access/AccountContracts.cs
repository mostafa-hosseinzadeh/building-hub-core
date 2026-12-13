using System.Text.Json.Serialization;
using BuildingHub.Contracts.Building;

namespace BuildingHub.Contracts.Access;

[JsonConverter(typeof(JsonStringEnumConverter<InterfaceLanguage>))]
public enum InterfaceLanguage
{
    Fa,
    En,
}

[JsonConverter(typeof(JsonStringEnumConverter<CalendarSystem>))]
public enum CalendarSystem
{
    Jalali,
    Gregorian,
}

/// <summary>A user's display preferences (R-0003 FR-6). A null value follows the building's default: Persian, the
/// building's currency unit and digits, and the Jalali calendar.</summary>
public sealed record UserPreferences(
    InterfaceLanguage? Language,
    CurrencyUnit? CurrencyUnit,
    DigitStyle? Digits,
    CalendarSystem? Calendar);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

/// <summary>Asks for a reset link by email. The answer is the same whether or not the login exists.</summary>
public sealed record ForgotPasswordRequest(string Login);

/// <summary>Sets a new password with the user id and token from the emailed link.</summary>
public sealed record ResetPasswordRequest(long UserId, string Token, string NewPassword);

/// <summary>Sets a password with an invitation or reset code. <c>Login</c> is the phone number or user name.</summary>
public sealed record RedeemCodeRequest(string Login, string Code, string NewPassword);

[JsonConverter(typeof(JsonStringEnumConverter<AccessCodePurpose>))]
public enum AccessCodePurpose
{
    Invitation,
    PasswordReset,
}

/// <summary>A code to give to the person, shown once. It works with <c>POST access/password/redeem</c> until
/// <c>ExpiresAt</c>: a week for an invitation, 24 hours for a reset code.</summary>
public sealed record IssuedCodeResponse(long UserId, AccessCodePurpose Purpose, string Code, DateTimeOffset ExpiresAt);

/// <summary>Creates an account without a password and an invitation code for it. The phone number is the main
/// identity (R-0003 FR-8); the user name is optional.</summary>
public sealed record CreateUserRequest(string DisplayName, string Phone, string? Email, string? UserName);

/// <summary>An account as the administrator sees it. <c>HasPassword</c> is false for an account that has not accepted
/// its invitation and for a bot-only account (R-0003 FR-10). <c>Roles</c> are the roles held today.</summary>
public sealed record UserSummary(
    long Id,
    string DisplayName,
    string? UserName,
    string Phone,
    string? Email,
    bool HasPassword,
    bool TotpEnabled,
    bool IsLockedOut,
    long? PersonId,
    IReadOnlyList<Role> Roles);

public sealed record ChangePhoneRequest(string Phone);

/// <summary>An administrator or auditor assignment (R-0004 FR-3). <c>ToDate</c> is the last day, inclusive.</summary>
public sealed record RoleAssignmentItem(long Id, long UserId, Role Role, DateOnly FromDate, DateOnly? ToDate);

/// <summary>Assigns a role. Only <c>Administrator</c> and <c>Auditor</c> are assigned; the manager changes through a
/// handover (<c>access.use_handover</c>), the other roles come from terms and tenures.</summary>
public sealed record AssignRoleRequest(long UserId, Role Role, DateOnly FromDate, DateOnly? ToDate);

public sealed record EndRoleAssignmentRequest(DateOnly ToDate);
