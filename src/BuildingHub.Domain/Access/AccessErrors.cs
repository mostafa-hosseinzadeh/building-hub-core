namespace BuildingHub.Domain.Access;

public static class AccessErrors
{
    /// <summary>The manager changes only through a handover (R-0004 AC-4).</summary>
    public const string UseHandover = "access.use_handover";

    /// <summary>The role comes from terms, handovers or tenures and cannot be assigned.</summary>
    public const string RoleNotAssignable = "access.role_not_assignable";

    public const string UserNameTaken = "access.user_name_taken";
    public const string PhoneTaken = "access.phone_taken";
    public const string PasswordTooShort = "validation.password_too_short";
    public const string PasswordTooCommon = "validation.password_too_common";
    public const string InvalidFormat = "validation.invalid_format";
}
