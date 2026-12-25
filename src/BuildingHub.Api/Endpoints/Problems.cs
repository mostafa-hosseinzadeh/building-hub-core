using BuildingHub.Contracts.Errors;
using BuildingHub.Domain.Common;

namespace BuildingHub.Api.Endpoints;

/// <summary>Turns expected failures into RFC 9457 problems with stable codes (docs/api/README.md).</summary>
internal static class Problems
{
    private static readonly Dictionary<string, int> StatusByCode = new(StringComparer.Ordinal)
    {
        [ErrorCodes.BuildingNotSetUp] = StatusCodes.Status409Conflict,
        [ErrorCodes.ApartmentNumberTaken] = StatusCodes.Status409Conflict,
        [ErrorCodes.BuildingAlreadyDivided] = StatusCodes.Status409Conflict,
        [ErrorCodes.BuildingNotDivided] = StatusCodes.Status409Conflict,
        [ErrorCodes.BlockInUse] = StatusCodes.Status409Conflict,
        [ErrorCodes.ApartmentBlockInUse] = StatusCodes.Status409Conflict,
        [ErrorCodes.NotFound] = StatusCodes.Status404NotFound,
        [ErrorCodes.TenantBuildingNotFound] = StatusCodes.Status404NotFound,
        [ErrorCodes.RouteTaken] = StatusCodes.Status409Conflict,
        [ErrorCodes.RouteFixed] = StatusCodes.Status409Conflict,
        [ErrorCodes.LookupLimit] = StatusCodes.Status429TooManyRequests,
        [ErrorCodes.NameChangeNotAllowed] = StatusCodes.Status409Conflict,
        [ErrorCodes.LinkedChangeNotAllowed] = StatusCodes.Status409Conflict,
        [ErrorCodes.MergeNotAllowed] = StatusCodes.Status409Conflict,
        [ErrorCodes.RedirectNotFound] = StatusCodes.Status404NotFound,
        [ErrorCodes.BuildingSuspended] = StatusCodes.Status403Forbidden,
        [ErrorCodes.BuildingReadOnly] = StatusCodes.Status403Forbidden,
        [ErrorCodes.StatusChangeNotAllowed] = StatusCodes.Status409Conflict,
        [ErrorCodes.TenureOverlap] = StatusCodes.Status409Conflict,
        [ErrorCodes.HeadcountOverlap] = StatusCodes.Status409Conflict,
        [ErrorCodes.VacancyOverlap] = StatusCodes.Status409Conflict,
        [ErrorCodes.PaymentDetailIsDefault] = StatusCodes.Status409Conflict,
        [ErrorCodes.UseHandover] = StatusCodes.Status409Conflict,
        [ErrorCodes.TotpAlreadyEnabled] = StatusCodes.Status409Conflict,
        [ErrorCodes.InvalidCredentials] = StatusCodes.Status401Unauthorized,
        [ErrorCodes.TotpInvalid] = StatusCodes.Status401Unauthorized,
        [ErrorCodes.TotpLoginExpired] = StatusCodes.Status401Unauthorized,
        [ErrorCodes.ApprovalUnavailable] = StatusCodes.Status409Conflict,
        [ErrorCodes.ApprovalLimit] = StatusCodes.Status429TooManyRequests,
        [ErrorCodes.ApprovalNotSent] = StatusCodes.Status502BadGateway,
        [ErrorCodes.ApprovalInvalid] = StatusCodes.Status409Conflict,
        [ErrorCodes.LockedOut] = StatusCodes.Status423Locked,
        [ErrorCodes.ForbiddenRole] = StatusCodes.Status403Forbidden,
        [ErrorCodes.AdministratorOnly] = StatusCodes.Status403Forbidden,
        [ErrorCodes.RoleAlreadyAssigned] = StatusCodes.Status409Conflict,
        [ErrorCodes.LastAdministrator] = StatusCodes.Status409Conflict,
        [ErrorCodes.VerificationRequired] = StatusCodes.Status409Conflict,
        [ErrorCodes.InvitationNotOpen] = StatusCodes.Status409Conflict,
        [ErrorCodes.NothingToConfirm] = StatusCodes.Status409Conflict,
        [ErrorCodes.NotInvitable] = StatusCodes.Status409Conflict,
        [ErrorCodes.MobileAlreadyVerified] = StatusCodes.Status409Conflict,
        [ErrorCodes.AccountAlreadyVerified] = StatusCodes.Status409Conflict,
        [ErrorCodes.EmailResetUnavailable] = StatusCodes.Status409Conflict,
        [ErrorCodes.UnknownWebhook] = StatusCodes.Status404NotFound,
        [ErrorCodes.BotNotConfigured] = StatusCodes.Status409Conflict,
        [ErrorCodes.BotUnreachable] = StatusCodes.Status502BadGateway,
        [ErrorCodes.LinkInvalid] = StatusCodes.Status400BadRequest,
        [ErrorCodes.AccountMerged] = StatusCodes.Status409Conflict,
        [ErrorCodes.MergeNotOpen] = StatusCodes.Status409Conflict,
        [ErrorCodes.NothingToMerge] = StatusCodes.Status409Conflict,
        [ErrorCodes.BuildingLimit] = StatusCodes.Status409Conflict,
        [ErrorCodes.AdministratorCreatesNone] = StatusCodes.Status403Forbidden,
        [ErrorCodes.Conflict] = StatusCodes.Status409Conflict,
        [ErrorCodes.TicketNotOpen] = StatusCodes.Status409Conflict,
        [ErrorCodes.ReopenNotAllowed] = StatusCodes.Status409Conflict,
        [ErrorCodes.TicketClosed] = StatusCodes.Status409Conflict,
        [ErrorCodes.ActionNotAvailable] = StatusCodes.Status409Conflict,
        [ErrorCodes.FeedbackReplied] = StatusCodes.Status409Conflict,
        [ErrorCodes.SubscriptionInactive] = StatusCodes.Status402PaymentRequired,
        [ErrorCodes.PeriodNotOffered] = StatusCodes.Status409Conflict,
        [ErrorCodes.ClaimAlreadyOpen] = StatusCodes.Status409Conflict,
        [ErrorCodes.ClaimNotOpen] = StatusCodes.Status409Conflict,
        [ErrorCodes.MonthBasisFixed] = StatusCodes.Status409Conflict,
        [ErrorCodes.PeriodClosed] = StatusCodes.Status409Conflict,
        [ErrorCodes.AccountInactive] = StatusCodes.Status409Conflict,
        [ErrorCodes.AccountIsSystem] = StatusCodes.Status409Conflict,
        [ErrorCodes.AccountHasBalance] = StatusCodes.Status409Conflict,
        [ErrorCodes.EntryNotReversible] = StatusCodes.Status409Conflict,
        [ErrorCodes.AlreadyReversed] = StatusCodes.Status409Conflict,
        [ErrorCodes.YearNotEnded] = StatusCodes.Status409Conflict,
        [ErrorCodes.YearOrder] = StatusCodes.Status409Conflict,
        [ErrorCodes.YearNotClosed] = StatusCodes.Status409Conflict,
        [ErrorCodes.StartUnchanged] = StatusCodes.Status409Conflict,
        [ErrorCodes.NoPlannedChange] = StatusCodes.Status409Conflict,
        [ErrorCodes.BooksNotStarted] = StatusCodes.Status409Conflict,
        [ErrorCodes.BooksStarted] = StatusCodes.Status409Conflict,
        [ErrorCodes.OpeningBankDiffers] = StatusCodes.Status409Conflict,
        [ErrorCodes.OpeningBalancesChanged] = StatusCodes.Status409Conflict,
        [ErrorCodes.RuleInUse] = StatusCodes.Status409Conflict,
        [ErrorCodes.RuleVersionInUse] = StatusCodes.Status409Conflict,
        [ErrorCodes.DecisionInUse] = StatusCodes.Status409Conflict,
        [ErrorCodes.OneActiveBankAccount] = StatusCodes.Status409Conflict,
        [ErrorCodes.BankAccountRequired] = StatusCodes.Status409Conflict,
        [ErrorCodes.BankAccountClosed] = StatusCodes.Status409Conflict,
        [ErrorCodes.ManagerPaymentDetailsRequired] = StatusCodes.Status409Conflict,
        [ErrorCodes.ExpenseReimbursed] = StatusCodes.Status409Conflict,
        [ErrorCodes.TransferNotReversible] = StatusCodes.Status409Conflict,
        [ErrorCodes.CostCategoryInUse] = StatusCodes.Status409Conflict,
        [ErrorCodes.ChargeIssued] = StatusCodes.Status409Conflict,
        [ErrorCodes.ChargeNotIssued] = StatusCodes.Status409Conflict,
        [ErrorCodes.ChargeHasPayments] = StatusCodes.Status409Conflict,
        [ErrorCodes.ChargePreviewOutdated] = StatusCodes.Status409Conflict,
        [ErrorCodes.ChargePeriodAlreadyIssued] = StatusCodes.Status409Conflict,
        [ErrorCodes.RecurringChargeStopped] = StatusCodes.Status409Conflict,
        [ErrorCodes.IdempotencyKeyReused] = StatusCodes.Status422UnprocessableEntity,
        [ErrorCodes.UnsupportedMediaType] = StatusCodes.Status415UnsupportedMediaType,
        [ErrorCodes.FileTooLarge] = StatusCodes.Status413PayloadTooLarge,
        [ErrorCodes.FileTypeNotAllowed] = StatusCodes.Status415UnsupportedMediaType,
        [ErrorCodes.TooManyUnusedFiles] = StatusCodes.Status409Conflict,
        [ErrorCodes.JobBusy] = StatusCodes.Status409Conflict,
    };

    /// <summary>A 400 with field errors when any error names a field; otherwise the first error with its status.</summary>
    public static IResult From(IReadOnlyList<DomainError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var fieldErrors = errors.Where(e => e.Field is not null).Select(e => new FieldError(e.Field!, e.Code, e.Apartments)).ToList();
        if (fieldErrors.Count > 0)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Some fields are not valid.",
                extensions: new Dictionary<string, object?> { ["code"] = ErrorCodes.InvalidRequest, ["errors"] = fieldErrors });
        }

        return Of(errors[0].Code, apartments: errors[0].Apartments, difference: errors[0].Difference);
    }

    public static IResult From<T>(Result<T> result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : From(result.Errors);
    }

    public static IResult Of(string code, string? title = null, IReadOnlyList<string>? apartments = null, long? difference = null)
    {
        var extensions = new Dictionary<string, object?> { ["code"] = code };
        if (apartments is not null)
        {
            extensions["apartments"] = apartments;
        }

        if (difference is not null)
        {
            extensions["difference"] = difference;
        }

        return TypedResults.Problem(
            statusCode: StatusByCode.GetValueOrDefault(code, StatusCodes.Status400BadRequest),
            title: title ?? "The request was refused.",
            extensions: extensions);
    }
}
