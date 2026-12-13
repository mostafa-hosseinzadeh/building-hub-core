namespace BuildingHub.Domain.Access;

public static class AccessErrors
{
    /// <summary>The manager changes only through a handover (R-0004 AC-4).</summary>
    public const string UseHandover = "access.use_handover";

    /// <summary>The role comes from terms, handovers or tenures and cannot be assigned.</summary>
    public const string RoleNotAssignable = "access.role_not_assignable";

    /// <summary>The same role is already assigned to the user for an overlapping period.</summary>
    public const string RoleAlreadyAssigned = "access.role_already_assigned";

    /// <summary>Ending the assignment would leave no administrator from some day on.</summary>
    public const string LastAdministrator = "access.last_administrator";

    /// <summary>Only an administrator may act on an account with a privileged role (R-0003 FR-9).</summary>
    public const string AdministratorOnly = "access.administrator_only";

    /// <summary>The account already has a password; issue a reset code instead of an invitation.</summary>
    public const string AccountAlreadyActive = "access.account_already_active";

    /// <summary>The person already has an account.</summary>
    public const string PersonHasAccount = "access.person_has_account";

    /// <summary>The login and code do not match an open code.</summary>
    public const string CodeInvalid = "access.code_invalid";

    /// <summary>The reset code is older than 24 hours (R-0003 AC-3).</summary>
    public const string ResetCodeExpired = "access.reset_code_expired";

    public const string InvitationExpired = "access.invitation_expired";

    /// <summary>The emailed reset link is wrong, used or older than 24 hours.</summary>
    public const string ResetLinkInvalid = "access.reset_link_invalid";

    /// <summary>Reset by email needs SMTP and the public address configured (R-0003 AC-2).</summary>
    public const string EmailResetUnavailable = "access.email_reset_unavailable";

    public const string WrongPassword = "access.wrong_password";

    public const string UserNameTaken = "access.user_name_taken";
    public const string PhoneTaken = "access.phone_taken";
    public const string PasswordTooShort = "validation.password_too_short";
    public const string PasswordTooCommon = "validation.password_too_common";
    public const string InvalidFormat = "validation.invalid_format";
}
