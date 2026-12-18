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

/// <summary>Sets a password with a reset code. <c>Login</c> is the phone number or user name.</summary>
public sealed record RedeemCodeRequest(string Login, string Code, string NewPassword);

[JsonConverter(typeof(JsonStringEnumConverter<AccessCodePurpose>))]
public enum AccessCodePurpose
{
    PasswordReset,
}

/// <summary>A reset code to give to the person, shown once. It works with <c>POST access/password/redeem</c> until
/// <c>ExpiresAt</c>, 24 hours later. Only the administrator issues them (R-0003 FR-5, revised by ADR 0021).</summary>
public sealed record IssuedCodeResponse(long UserId, AccessCodePurpose Purpose, string Code, DateTimeOffset ExpiresAt);

/// <summary>An account as the administrator sees it. <c>HasPassword</c> is false for an account that has not set a
/// password yet, such as one created by verification (R-0003 FR-10). <c>PersonId</c> is the verified person who owns
/// it, null while the mobile is not verified. <c>Roles</c> are the roles held today. <c>MaxBuildings</c> is the
/// account's own limit on buildings it may create (null follows the platform's); <c>MergedIntoId</c> names the account
/// this one was merged into, which leaves it locked.</summary>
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
    IReadOnlyList<Role> Roles,
    int? MaxBuildings = null,
    long? MergedIntoId = null);

/// <summary>The account's own limit on buildings it may create (R-0023 FR-2): 0 to 1000, or null to follow the
/// platform's.</summary>
public sealed record BuildingLimitRequest(int? MaxBuildings);

/// <summary>An administrator assignment to an account (<c>UserId</c>), or an auditor assignment to a building's record
/// (<c>PartyId</c>) (R-0004 FR-3). <c>ToDate</c> is the last day, inclusive.</summary>
public sealed record RoleAssignmentItem(long Id, long? UserId, long? PartyId, Role Role, DateOnly FromDate, DateOnly? ToDate);

/// <summary>Assigns the platform role <c>Administrator</c> to an account. The manager changes through a handover
/// (<c>access.use_handover</c>); the other roles come from terms, tenures and building assignments.</summary>
public sealed record AssignRoleRequest(long UserId, Role Role, DateOnly FromDate, DateOnly? ToDate);

/// <summary>Assigns the building role <c>Auditor</c> to one of the building's Real records. With a mobile, the record
/// becomes an invitation, and the role reaches whoever accepts it (ADR 0021 point 4).</summary>
public sealed record AssignBuildingRoleRequest(long PartyId, Role Role, DateOnly FromDate, DateOnly? ToDate);

public sealed record EndRoleAssignmentRequest(DateOnly ToDate);
