using BuildingHub.Api.Access;
using BuildingHub.Api.Hosting;
using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Common;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using BuildingHub.Infrastructure.Access;
using Microsoft.AspNetCore.Identity;
using AccessCodePurpose = BuildingHub.Domain.Access.AccessCodePurpose;
using CalendarSystem = BuildingHub.Contracts.Access.CalendarSystem;

namespace BuildingHub.Api.Endpoints;

/// <summary>The user's own account (password, preferences), password recovery, and account and role administration
/// (R-0003 FR-2, FR-5, FR-6, FR-8 to FR-10; R-0004 FR-3).</summary>
internal static class AccountEndpoints
{
    public static RouteGroupBuilder MapAccountEndpoints(this RouteGroupBuilder api)
    {
        var access = api.MapGroup("/access").WithTags("Access");
        MapOwnAccount(access.MapGroup("/account"));
        MapRecovery(access.MapGroup("/password"));
        MapUsers(access.MapGroup("/users"));
        MapRoleAssignments(access.MapGroup("/role-assignments"), Policies.Administration, "");
        return access;
    }

    private static void MapOwnAccount(RouteGroupBuilder account)
    {
        account.MapGet("/preferences", async (HttpContext context, UserManager<UserAccount> users) =>
                await users.GetUserAsync(context.User) is { } user ? Results.Ok(Preferences(user)) : Problems.Of(Contracts.Errors.ErrorCodes.Unauthorized))
            .RequirePolicy(Policies.Authenticated)
            .WithName("GetPreferences")
            .Produces<UserPreferences>();

        account.MapPost("/preferences", async (UserPreferences request, HttpContext context, UserManager<UserAccount> users) =>
            {
                var user = await users.GetUserAsync(context.User);
                if (user is null)
                {
                    return Problems.Of(Contracts.Errors.ErrorCodes.Unauthorized);
                }

                user.PreferredLanguage = Map<InterfaceLanguage, UiLanguage>(request.Language);
                user.PreferredCurrencyUnit = Map<Contracts.Building.CurrencyUnit, Domain.Buildings.CurrencyUnit>(request.CurrencyUnit);
                user.PreferredDigits = Map<Contracts.Building.DigitStyle, Domain.Buildings.DigitStyle>(request.Digits);
                user.PreferredCalendar = Map<CalendarSystem, Domain.Access.CalendarSystem>(request.Calendar);
                var result = await users.UpdateAsync(user);
                return result.Succeeded
                    ? Results.Ok(Preferences(user))
                    : throw new InvalidOperationException("Identity refused the change: " + string.Join(", ", result.Errors.Select(e => e.Code)));
            })
            .RequirePolicy(Policies.Authenticated)
            .WithName("SavePreferences")
            .Produces<UserPreferences>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        account.MapPost("/password", ChangePasswordAsync)
            .RequirePolicy(Policies.Authenticated)
            .RequireRateLimiting(RateLimitingPolicies.Sensitive)
            .WithName("ChangePassword")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest);
    }

    private static void MapRecovery(RouteGroupBuilder password)
    {
        password.MapPost("/forgot", async (ForgotPasswordRequest request, PasswordResetEmails emails, CancellationToken cancellationToken) =>
            {
                var result = await emails.RequestAsync(request.Login, cancellationToken);
                return result.IsSuccess ? Results.Accepted() : Problems.From(result.Errors);
            })
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingPolicies.Sensitive)
            .WithName("ForgotPassword")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status409Conflict);

        password.MapPost("/reset", async (ResetPasswordRequest request, PasswordResetEmails emails, CancellationToken cancellationToken) =>
                NoContent(await emails.ResetAsync(request.UserId, request.Token, request.NewPassword, cancellationToken)))
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingPolicies.Sensitive)
            .WithName("ResetPassword")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        password.MapPost("/redeem", async (RedeemCodeRequest request, Accounts accounts, CancellationToken cancellationToken) =>
                NoContent(await accounts.RedeemCodeAsync(request, cancellationToken)))
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingPolicies.Sensitive)
            .WithName("RedeemCode")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest);
    }

    private static void MapUsers(RouteGroupBuilder users)
    {
        users.MapGet("/", async (string? search, int? page, int? pageSize, Accounts accounts, CancellationToken cancellationToken) =>
                Problems.From(await accounts.ListAsync(search, page, pageSize, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("ListUsers")
            .Produces<PagedList<UserSummary>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        users.MapGet("/{id:long}", async (long id, Accounts accounts, CancellationToken cancellationToken) =>
                Problems.From(await accounts.GetAsync(id, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("GetUser")
            .Produces<UserSummary>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        users.MapPost("/", async (CreateUserRequest request, Accounts accounts, CancellationToken cancellationToken) =>
                Problems.From(await accounts.CreateAsync(request, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("CreateUser")
            .Produces<IssuedCodeResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        users.MapPost("/{id:long}/invitation", async (long id, Accounts accounts, CancellationToken cancellationToken) =>
                Problems.From(await accounts.IssueCodeAsync(id, AccessCodePurpose.Invitation, cancellationToken)))
            .RequirePolicy(Policies.AccountSupport)
            .WithName("IssueInvitation")
            .Produces<IssuedCodeResponse>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        users.MapPost("/{id:long}/reset-code", async (long id, Accounts accounts, CancellationToken cancellationToken) =>
                Problems.From(await accounts.IssueCodeAsync(id, AccessCodePurpose.PasswordReset, cancellationToken)))
            .RequirePolicy(Policies.AccountSupport)
            .WithName("IssueResetCode")
            .Produces<IssuedCodeResponse>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        users.MapPost("/{id:long}/phone", async (long id, ChangePhoneRequest request, Accounts accounts, CancellationToken cancellationToken) =>
                Problems.From(await accounts.ChangePhoneAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.AccountSupport)
            .WithName("ChangePhone")
            .Produces<UserSummary>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>Role assignments: administrators on the platform (<see cref="Policies.Administration"/>), auditors in
    /// a building by its manager (<see cref="Policies.BuildingConfiguration"/>). The use case accepts only the role of
    /// the place it is called in.</summary>
    internal static void MapRoleAssignments(RouteGroupBuilder assignments, string policy, string namePrefix)
    {
        assignments.MapGet("/", async (long? userId, RoleAssignments service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListAsync(userId, cancellationToken)))
            .RequirePolicy(policy)
            .WithName($"List{namePrefix}RoleAssignments")
            .Produces<IReadOnlyList<RoleAssignmentItem>>()
            .ProducesProblem(StatusCodes.Status403Forbidden);

        assignments.MapPost("/", async (AssignRoleRequest request, RoleAssignments service, CancellationToken cancellationToken) =>
                Problems.From(await service.AssignAsync(request, cancellationToken)))
            .RequirePolicy(policy)
            .WithName($"Assign{namePrefix}Role")
            .Produces<RoleAssignmentItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        assignments.MapPost("/{id:long}/end", async (long id, EndRoleAssignmentRequest request, RoleAssignments service, CancellationToken cancellationToken) =>
                Problems.From(await service.EndAsync(id, request, cancellationToken)))
            .RequirePolicy(policy)
            .WithName($"End{namePrefix}RoleAssignment")
            .Produces<RoleAssignmentItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    /// <summary>Changes the signed-in user's password; other sessions end, this one is renewed.</summary>
    private static async Task<IResult> ChangePasswordAsync(
        ChangePasswordRequest request,
        HttpContext context,
        UserManager<UserAccount> users,
        SignInManager<UserAccount> signIn,
        AuditLog audit,
        IAppDb db,
        CancellationToken cancellationToken)
    {
        var user = await users.GetUserAsync(context.User);
        if (user is null)
        {
            return Problems.Of(Contracts.Errors.ErrorCodes.Unauthorized);
        }

        var errors = new List<DomainError>();
        if (!await users.CheckPasswordAsync(user, request.CurrentPassword ?? ""))
        {
            errors.Add(new DomainError(AccessErrors.WrongPassword, "currentPassword"));
        }

        UserAccountService.ValidatePassword(request.NewPassword, "newPassword", errors);
        if (errors.Count > 0)
        {
            audit.Record("access.password_change_failed", nameof(UserAccount), user.Id);
            await db.SaveAsync(cancellationToken);
            return Problems.From(errors);
        }

        audit.Record("access.password_changed", nameof(UserAccount), user.Id);
        var result = await users.ChangePasswordAsync(user, request.CurrentPassword!, request.NewPassword);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException("Identity refused the change: " + string.Join(", ", result.Errors.Select(e => e.Code)));
        }

        await signIn.RefreshSignInAsync(user);
        return Results.NoContent();
    }

    public static UserPreferences Preferences(UserAccount user) => new(
        Map<UiLanguage, InterfaceLanguage>(user.PreferredLanguage),
        Map<Domain.Buildings.CurrencyUnit, Contracts.Building.CurrencyUnit>(user.PreferredCurrencyUnit),
        Map<Domain.Buildings.DigitStyle, Contracts.Building.DigitStyle>(user.PreferredDigits),
        Map<Domain.Access.CalendarSystem, CalendarSystem>(user.PreferredCalendar));

    /// <summary>Maps between enums of the same names in Contracts and Domain.</summary>
    private static TTo? Map<TFrom, TTo>(TFrom? value)
        where TFrom : struct, Enum
        where TTo : struct, Enum =>
        value is null ? null : Enum.Parse<TTo>(value.Value.ToString());

    private static IResult NoContent(Result<bool> result) => result.IsSuccess ? Results.NoContent() : Problems.From(result.Errors);
}
