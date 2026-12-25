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

    /// <summary>The login and code do not match an open code.</summary>
    public const string CodeInvalid = "access.code_invalid";

    /// <summary>The reset code is older than 24 hours (R-0003 AC-3).</summary>
    public const string ResetCodeExpired = "access.reset_code_expired";

    /// <summary>The emailed reset link is wrong, used or older than 24 hours.</summary>
    public const string ResetLinkInvalid = "access.reset_link_invalid";

    /// <summary>Reset by email needs SMTP and the public address configured (R-0003 AC-2).</summary>
    public const string EmailResetUnavailable = "access.email_reset_unavailable";

    public const string WrongPassword = "access.wrong_password";

    /// <summary>The user cannot approve in the bot (R-0021 FR-16, AC-12, AC-14).</summary>
    public const string ApprovalUnavailable = "access.approval_unavailable";

    /// <summary>Too many approval requests in a short time.</summary>
    public const string ApprovalLimit = "access.approval_limit";

    /// <summary>The approval request could not be sent to the chat.</summary>
    public const string ApprovalNotSent = "access.approval_not_sent";

    /// <summary>The approval is not one for this sign-in or action, is too old, or was used (R-0021 AC-11).</summary>
    public const string ApprovalInvalid = "access.approval_invalid";

    public const string UserNameTaken = "access.user_name_taken";
    public const string PhoneTaken = "access.phone_taken";

    /// <summary>The account was merged into another by the administrator (ADR 0021 point 9) and stays locked.</summary>
    public const string AccountMerged = "access.account_merged";
    public const string PasswordTooShort = "validation.password_too_short";
    public const string PasswordTooCommon = "validation.password_too_common";
    public const string InvalidFormat = "validation.invalid_format";
}
