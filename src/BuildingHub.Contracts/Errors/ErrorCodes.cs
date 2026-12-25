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

    /// <summary>The user cannot approve in the bot: no linked chat, no TOTP, or a sign-in the bot already took part in.</summary>
    public const string ApprovalUnavailable = "access.approval_unavailable";

    /// <summary>Too many approval requests in a short time; the code of the app still works.</summary>
    public const string ApprovalLimit = "access.approval_limit";

    /// <summary>The request could not be sent to the chat.</summary>
    public const string ApprovalNotSent = "access.approval_not_sent";

    /// <summary>The approval is not one for this sign-in or action in this browser session, is too old, or was used.</summary>
    public const string ApprovalInvalid = "access.approval_invalid";

    public const string RoleAlreadyAssigned = "access.role_already_assigned";
    public const string LastAdministrator = "access.last_administrator";
    public const string AdministratorOnly = "access.administrator_only";
    public const string CodeInvalid = "access.code_invalid";
    public const string ResetCodeExpired = "access.reset_code_expired";
    public const string ResetLinkInvalid = "access.reset_link_invalid";
    public const string EmailResetUnavailable = "access.email_reset_unavailable";
    public const string WrongPassword = "access.wrong_password";

    // Building (R-0001, R-0028)
    public const string BuildingNotSetUp = "building.not_set_up";
    public const string BuildingAlreadyLive = "building.already_live";
    public const string ApartmentNumberTaken = "building.apartment_number_taken";
    public const string BlockNameTaken = "building.block_name_taken";
    public const string BuildingAlreadyDivided = "building.already_divided";
    public const string BuildingNotDivided = "building.not_divided";
    public const string BlockInUse = "building.block_in_use";

    /// <summary>A charge for its block alone was issued to the apartment, so its block is fixed.</summary>
    public const string ApartmentBlockInUse = "building.apartment_block_in_use";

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

    /// <summary>The new number is the one the record already has.</summary>
    public const string SameMobile = "parties.same_mobile";

    // Verified persons and memberships (R-0023 FR-7, FR-11; ADR 0021)

    /// <summary>The signed-in user has not verified their mobile yet (R-0023 AC-13).</summary>
    public const string VerificationRequired = "tenancy.verification_required";

    /// <summary>The invitation is not open to this user.</summary>
    public const string InvitationNotOpen = "tenancy.invitation_not_open";

    /// <summary>The record has no acceptance waiting for the manager's confirmation.</summary>
    public const string NothingToConfirm = "tenancy.nothing_to_confirm";

    /// <summary>The record cannot be an invitation: a company, without a mobile or role, or already linked.</summary>
    public const string NotInvitable = "tenancy.not_invitable";

    /// <summary>A verified person already holds the mobile.</summary>
    public const string MobileAlreadyVerified = "identity.mobile_already_verified";

    /// <summary>The account already belongs to a verified person.</summary>
    public const string AccountAlreadyVerified = "identity.account_already_verified";

    public const string RouteUnchanged = "tenancy.route_unchanged";

    // The platform bot and one-time links (R-0021 FR-15; ADR 0018, ADR 0021)

    /// <summary>The shared contact is not the sender's own (R-0021 AC-2, R-0023 AC-10); said in the bot.</summary>
    public const string ContactNotOwn = "messaging.contact_not_own";

    /// <summary>The webhook's provider or secret is wrong.</summary>
    public const string UnknownWebhook = "messaging.unknown_webhook";

    /// <summary>The platform bot has no token yet.</summary>
    public const string BotNotConfigured = "messaging.bot_not_configured";

    /// <summary>The messenger refused the token or could not be reached.</summary>
    public const string BotUnreachable = "messaging.bot_unreachable";

    /// <summary>The sign-in or reset link is unknown, used, revoked or expired.</summary>
    public const string LinkInvalid = "access.link_invalid";

    /// <summary>The account was merged into another and stays locked.</summary>
    public const string AccountMerged = "access.account_merged";

    /// <summary>The merge is approved, refused, or one of its persons changed meanwhile.</summary>
    public const string MergeNotOpen = "identity.merge_not_open";

    /// <summary>The account has no verified person to keep in a merge; it verifies with the connect link.</summary>
    public const string NothingToMerge = "identity.nothing_to_merge";

    /// <summary>The user created as many buildings as their limit allows.</summary>
    public const string BuildingLimit = "tenancy.building_limit";

    /// <summary>The administrator does not create buildings.</summary>
    public const string AdministratorCreatesNone = "tenancy.administrator_creates_none";

    // Tickets and feedback (R-0024)

    /// <summary>The ticket is resolved or closed: reopen it before replying.</summary>
    public const string TicketNotOpen = "support.ticket_not_open";

    /// <summary>The ticket is not resolved or closed, or was closed more than 14 days ago.</summary>
    public const string ReopenNotAllowed = "support.reopen_not_allowed";

    /// <summary>The ticket is closed already.</summary>
    public const string TicketClosed = "support.ticket_closed";

    /// <summary>The action is not offered for this ticket's category, or it was approved already.</summary>
    public const string ActionNotAvailable = "support.action_not_available";

    /// <summary>The feedback has a reply already.</summary>
    public const string FeedbackReplied = "support.feedback_replied";

    /// <summary>The building's subscription is unpaid past the grace days: it is read-only but for the manager's
    /// subscription claims, tickets and export (R-0026 FR-8; 402).</summary>
    public const string SubscriptionInactive = "billing.subscription_inactive";

    /// <summary>The administrator does not offer this period kind now.</summary>
    public const string PeriodNotOffered = "billing.period_not_offered";

    /// <summary>The building has an open subscription claim already.</summary>
    public const string ClaimAlreadyOpen = "billing.claim_already_open";

    /// <summary>The subscription claim was accepted or rejected already.</summary>
    public const string ClaimNotOpen = "billing.claim_not_open";

    /// <summary>The month basis of subscription periods is chosen once, when the installation is set up.</summary>
    public const string MonthBasisFixed = "billing.month_basis_fixed";

    /// <summary>The job is running; "Run now" waits until it ends.</summary>
    public const string JobBusy = "jobs.busy";
    public const string RedirectNotFound = "tenancy.redirect_not_found";
    public const string TenantBuildingNotFound = "tenancy.building_not_found";
    public const string BuildingSuspended = "tenancy.building_suspended";
    public const string BuildingReadOnly = "tenancy.building_read_only";
    public const string StatusChangeNotAllowed = "tenancy.status_change_not_allowed";

    // Ledger (R-0007)

    /// <summary>The debits and credits of a fund in the entry are not equal (AC-1).</summary>
    public const string FundUnbalanced = "ledger.fund_unbalanced";

    /// <summary>The fiscal year of the entry's date is closed (AC-4).</summary>
    public const string PeriodClosed = "ledger.period_closed";

    /// <summary>No fiscal year covers the entry's date.</summary>
    public const string NoFiscalYear = "ledger.no_fiscal_year";

    /// <summary>The account is deactivated.</summary>
    public const string AccountInactive = "ledger.account_inactive";

    /// <summary>Another account of the building has the code.</summary>
    public const string AccountCodeTaken = "ledger.account_code_taken";

    /// <summary>The system posts to the account itself, so it stays active (R-0007 FR-1).</summary>
    public const string AccountIsSystem = "ledger.account_is_system";

    /// <summary>The account has a balance in an open fiscal year, so it stays active (R-0007 FR-1).</summary>
    public const string AccountHasBalance = "ledger.account_has_balance";

    /// <summary>A manual adjusting entry must not use the account (R-0007 FR-9).</summary>
    public const string AccountNotAllowed = "ledger.account_not_allowed";

    /// <summary>Only adjusting entries are reversed from the journal (R-0007 FR-3).</summary>
    public const string EntryNotReversible = "ledger.entry_not_reversible";

    /// <summary>The entry was reversed already; an entry is reversed once.</summary>
    public const string AlreadyReversed = "ledger.already_reversed";

    /// <summary>A fiscal year closes only after it has ended (R-0007 FR-7).</summary>
    public const string YearNotEnded = "ledger.year_not_ended";

    /// <summary>Years close in order, and only the last closed year reopens (R-0007 FR-7).</summary>
    public const string YearOrder = "ledger.year_order";

    /// <summary>The fiscal year to reopen is open.</summary>
    public const string YearNotClosed = "ledger.year_not_closed";

    /// <summary>Fiscal years start on that day already.</summary>
    public const string StartUnchanged = "ledger.start_unchanged";

    /// <summary>No change of the fiscal-year start is waiting, or its gap-filler period started (R-0007 FR-5).</summary>
    public const string NoPlannedChange = "ledger.no_planned_change";

    /// <summary>The books have not started: nothing is posted before the opening balances are confirmed (R-0032 FR-7,
    /// AC-6).</summary>
    public const string BooksNotStarted = "ledger.books_not_started";

    /// <summary>The books started already: the opening balances are corrected, no longer edited (R-0032 FR-9).</summary>
    public const string BooksStarted = "ledger.books_started";

    /// <summary>The funds' opening money in the bank is not the building's part of the account. The problem has a
    /// <c>difference</c>, that part less the money of the funds in rials (R-0032 AC-2).</summary>
    public const string OpeningBankDiffers = "ledger.opening_bank_differs";

    /// <summary>The opening balances changed after they were shown (R-0032 FR-5).</summary>
    public const string OpeningBalancesChanged = "ledger.opening_balances_changed";

    /// <summary>More of the opening debt was paid already (R-0032 FR-9).</summary>
    public const string OpeningDebtPaid = "ledger.opening_debt_paid";

    // Files (R-0017)

    /// <summary>The upload is over 5 MB (FR-1; 413), or, as a field error, the stored file is over the building's limit.</summary>
    public const string FileTooLarge = "files.too_large";

    /// <summary>The content is not a JPEG, PNG, WebP or PDF (FR-1, AC-1; 415), or the field takes images only.</summary>
    public const string FileTypeNotAllowed = "files.type_not_allowed";

    /// <summary>The image is damaged or incomplete.</summary>
    public const string ImageUnreadable = "files.image_unreadable";

    /// <summary>The image has more pixels than the server decodes.</summary>
    public const string ImageTooLarge = "files.image_too_large";

    /// <summary>More files than the record takes; a field error.</summary>
    public const string TooManyFiles = "files.too_many";

    /// <summary>The user has too many uploads that no record uses yet (409).</summary>
    public const string TooManyUnusedFiles = "files.too_many_unused";

    // Rules and decisions (R-0006)

    /// <summary>An issued charge follows the version, so it no longer changes (FR-5, AC-1; 409): add a new version.</summary>
    /// <summary>A draft or a recurring charge follows the rule, so its only version stays.</summary>
    public const string RuleInUse = "rules.rule_in_use";

    public const string RuleVersionInUse = "rules.version_in_use";

    /// <summary>An issued charge follows a rule version of the decision, which then only takes files (FR-1; 409).</summary>
    public const string DecisionInUse = "rules.decision_in_use";

    /// <summary>A version starts after the one before it and after the days of the charges that follow that one; a field
    /// error.</summary>
    public const string RuleStartTooEarly = "rules.start_too_early";

    /// <summary>Issued charges follow the rule after the wanted last day; a field error.</summary>
    public const string RuleEndTooEarly = "rules.end_too_early";

    // Idempotency of financial POSTs (ADR 0010)

    /// <summary>The <c>Idempotency-Key</c> header is missing or not a UUID.</summary>
    public const string IdempotencyKeyRequired = "idempotency.key_required";

    /// <summary>The key was used for another request.</summary>
    public const string IdempotencyKeyReused = "idempotency.key_reused";

    // People (R-0002)
    public const string CoOwnerSharesNot100 = "people.coowner_shares_not_100";
    public const string TenureOverlap = "people.tenure_overlap";
    public const string HeadcountOverlap = "people.headcount_overlap";
    public const string VacancyOverlap = "people.vacancy_overlap";

    // Service providers and payment details (R-0027)
    /// <summary>The payment detail is the default one while others exist: make another the default first (FR-4).</summary>
    public const string PaymentDetailIsDefault = "people.payment_detail_is_default";

    /// <summary>Another service category has the name (FR-1); a field error.</summary>
    public const string CategoryNameTaken = "people.category_name_taken";

    // Money accounts and spending (R-0012, R-0027, R-0029)

    /// <summary>The building has an active bank account already: replace it (R-0012 AC-2).</summary>
    public const string OneActiveBankAccount = "treasury.one_active_bank_account";

    /// <summary>Nothing is paid from or into the bank before the building's bank account is added (R-0029 FR-5).</summary>
    public const string BankAccountRequired = "treasury.bank_account_required";

    /// <summary>The bank account was replaced, so it no longer changes.</summary>
    public const string BankAccountClosed = "treasury.bank_account_closed";

    /// <summary>The check digits of the building's own IBAN are wrong (R-0029 AC-3); a field error.</summary>
    public const string IbanInvalid = "treasury.iban_invalid";

    /// <summary>The check digit of the building's own card number is wrong (R-0029 FR-3); a field error.</summary>
    public const string CardInvalid = "treasury.card_invalid";

    /// <summary>The reserve is above the bank's largest one (R-0029 AC-4); a field error.</summary>
    public const string ReserveTooLarge = "treasury.reserve_too_large";

    /// <summary>The manager of the term has no payment details of their own (R-0027 AC-4).</summary>
    public const string ManagerPaymentDetailsRequired = "treasury.manager_payment_details_required";

    /// <summary>More than the fund owes the manager (R-0012 FR-2); a field error.</summary>
    public const string MoreThanOwed = "treasury.more_than_owed";

    /// <summary>The manager was paid back for the expense: reverse the reimbursement first.</summary>
    public const string ExpenseReimbursed = "treasury.expense_reimbursed";

    /// <summary>The fund has less than that where the money leaves; a field error.</summary>
    public const string BalanceTooLow = "treasury.balance_too_low";

    /// <summary>A replacement of the bank account is not reversed: replace the account again.</summary>
    public const string TransferNotReversible = "treasury.transfer_not_reversible";

    // Cost categories and charges (R-0008)

    /// <summary>A record uses the category, so its payer, fund and accounts stay.</summary>
    public const string CostCategoryInUse = "charges.category_in_use";

    /// <summary>Another cost category of the building has the name; a field error.</summary>
    public const string CostCategoryNameTaken = "charges.category_name_taken";

    /// <summary>The category is inactive or has no expense account; a field error.</summary>
    public const string CostCategoryNotOffered = "charges.category_not_offered";

    /// <summary>On some days of the period nobody owes an apartment's share.</summary>
    public const string ChargeNoPayer = "charges.no_payer";

    /// <summary>The area, ratio or number of residents a line is split by is missing for some days of an apartment.</summary>
    public const string ChargeValueMissing = "charges.value_missing";

    /// <summary>No apartment is left to pay a charge line.</summary>
    public const string ChargeNobodyPays = "charges.nobody_pays";

    /// <summary>No version of the rule a line follows is in force on the last day of the period.</summary>
    public const string ChargeRuleNotInForce = "charges.rule_not_in_force";

    /// <summary>The rule of a line asks for a manual list and the line has an amount, or the reverse.</summary>
    public const string ChargeAmountMissing = "charges.amount_missing";

    /// <summary>The expense a line recovers was reversed.</summary>
    public const string ChargeExpenseReversed = "charges.expense_reversed";

    /// <summary>The charge was issued, so it no longer changes.</summary>
    public const string ChargeIssued = "charges.batch_issued";

    /// <summary>Only an issued charge is reversed.</summary>
    public const string ChargeNotIssued = "charges.batch_not_issued";

    /// <summary>Payments were allocated to debts of the charge; <c>apartments</c> names whose.</summary>
    public const string ChargeHasPayments = "charges.batch_has_payments";

    /// <summary>The shares changed after the preview: look at a new one.</summary>
    public const string ChargePreviewOutdated = "charges.preview_outdated";

    /// <summary>The recurring charge was issued for days of the period already.</summary>
    public const string ChargePeriodAlreadyIssued = "charges.period_already_issued";

    /// <summary>The recurring charge is stopped.</summary>
    public const string RecurringChargeStopped = "charges.recurring_stopped";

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
