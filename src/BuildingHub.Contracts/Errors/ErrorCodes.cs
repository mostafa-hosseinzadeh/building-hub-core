namespace BuildingHub.Contracts.Errors;

/// <summary>
/// Stable error codes returned in the <c>code</c> member of every RFC 9457 response (docs/api/README.md).
/// The client shows localized text by code; never rename a published code.
/// </summary>
public static class ErrorCodes
{
    public const string InvalidRequest = "validation.invalid_request";
    public const string Unauthorized = "access.unauthenticated";
    public const string Forbidden = "access.forbidden";
    public const string NotFound = "http.not_found";
    public const string MethodNotAllowed = "http.method_not_allowed";
    public const string Conflict = "concurrency.conflict";
    public const string PayloadTooLarge = "http.payload_too_large";
    public const string UnsupportedMediaType = "http.unsupported_media_type";
    public const string TooManyRequests = "http.too_many_requests";
    public const string ServerError = "server.error";
    public const string Unavailable = "server.unavailable";

    // Access (R-0003, R-0004)
    public const string InvalidCredentials = "access.invalid_credentials";
    public const string LockedOut = "access.locked_out";
    public const string TotpInvalid = "access.totp_invalid";
    public const string TotpEnrolmentRequired = "access.totp_enrolment_required";
    public const string ForbiddenRole = "access.forbidden_role";
    public const string AntiforgeryFailed = "access.antiforgery_failed";
    public const string UserNameTaken = "access.user_name_taken";
    public const string PhoneTaken = "access.phone_taken";
    public const string UseHandover = "access.use_handover";
    public const string RoleNotAssignable = "access.role_not_assignable";
    public const string TotpAlreadyEnabled = "access.totp_already_enabled";
    public const string TotpLoginExpired = "access.totp_login_expired";
    public const string RoleAlreadyAssigned = "access.role_already_assigned";
    public const string LastAdministrator = "access.last_administrator";
    public const string AdministratorOnly = "access.administrator_only";
    public const string AccountAlreadyActive = "access.account_already_active";
    public const string CodeInvalid = "access.code_invalid";
    public const string ResetCodeExpired = "access.reset_code_expired";
    public const string InvitationExpired = "access.invitation_expired";
    public const string ResetLinkInvalid = "access.reset_link_invalid";
    public const string EmailResetUnavailable = "access.email_reset_unavailable";
    public const string WrongPassword = "access.wrong_password";

    // Building (R-0001)
    public const string BuildingNotSetUp = "building.not_set_up";
    public const string BuildingAlreadyLive = "building.already_live";
    public const string ApartmentNumberTaken = "building.apartment_number_taken";
    public const string EffectiveDateTooEarly = "building.effective_date_too_early";

    // Tenancy (R-0023, ADR 0020)
    public const string RouteInvalid = "tenancy.route_invalid";
    public const string RouteReserved = "tenancy.route_reserved";
    public const string RouteTaken = "tenancy.route_taken";
    public const string RouteFixed = "tenancy.route_fixed";

    /// <summary>The manager reached the day's limit of mobile lookups (R-0023 AC-5).</summary>
    public const string LookupLimit = "tenancy.lookup_limit";

    /// <summary>A linked record's name belongs to its verified person (R-0023 AC-7).</summary>
    public const string NameChangeNotAllowed = "parties.name_change_not_allowed";

    /// <summary>A linked record's kind and mobile belong to its verified person.</summary>
    public const string LinkedChangeNotAllowed = "parties.linked_change_not_allowed";

    /// <summary>Two records cannot be merged.</summary>
    public const string MergeNotAllowed = "parties.merge_not_allowed";
    public const string RouteUnchanged = "tenancy.route_unchanged";
    public const string RedirectNotFound = "tenancy.redirect_not_found";
    public const string TenantBuildingNotFound = "tenancy.building_not_found";
    public const string BuildingSuspended = "tenancy.building_suspended";
    public const string BuildingReadOnly = "tenancy.building_read_only";
    public const string StatusChangeNotAllowed = "tenancy.status_change_not_allowed";

    // People (R-0002)
    public const string CoOwnerSharesNot100 = "people.coowner_shares_not_100";
    public const string TenureOverlap = "people.tenure_overlap";
    public const string HeadcountOverlap = "people.headcount_overlap";
    public const string VacancyOverlap = "people.vacancy_overlap";

    // Field errors, in the errors array of a 400 response
    public const string Required = "validation.required";
    public const string TooLong = "validation.too_long";
    public const string InvalidFormat = "validation.invalid_format";
    public const string InvalidTimeZone = "validation.invalid_time_zone";
    public const string PasswordTooShort = "validation.password_too_short";
    public const string PasswordTooCommon = "validation.password_too_common";
    public const string MustBePositive = "validation.must_be_positive";
    public const string OutOfRange = "validation.out_of_range";
    public const string EndBeforeStart = "validation.end_before_start";
    public const string Duplicate = "validation.duplicate";
    public const string NotApplicable = "validation.not_applicable";
    public const string UnknownReference = "validation.unknown_reference";

    /// <summary>The generic code for a status when the endpoint did not give a more specific one.</summary>
    public static string ForStatus(int status) => status switch
    {
        400 => InvalidRequest,
        401 => Unauthorized,
        403 => Forbidden,
        404 => NotFound,
        405 => MethodNotAllowed,
        409 => Conflict,
        413 => PayloadTooLarge,
        415 => UnsupportedMediaType,
        429 => TooManyRequests,
        503 => Unavailable,
        _ when status >= 500 => ServerError,
        _ => InvalidRequest,
    };
}
