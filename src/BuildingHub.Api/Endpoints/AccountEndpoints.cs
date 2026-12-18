using BuildingHub.Api.Access;
using BuildingHub.Api.Hosting;
using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Application.Tenancy;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using BuildingHub.Infrastructure.Access;
using Microsoft.AspNetCore.Identity;
using CalendarSystem = BuildingHub.Contracts.Access.CalendarSystem;

namespace BuildingHub.Api.Endpoints;

/// <summary>The user's own account (password, preferences) and invitations, password recovery, and account and role
/// administration with the administrator's manual verification (R-0003 FR-5, FR-6, FR-10; R-0004 FR-3; R-0023 FR-7,
/// FR-11; ADR 0021).</summary>
internal static class AccountEndpoints
{
    public static RouteGroupBuilder MapAccountEndpoints(this RouteGroupBuilder api)
    {
        var access = api.MapGroup("/access").WithTags("Access");
        MapOwnAccount(access.MapGroup("/account"));
        MapRecovery(access.MapGroup("/password"));
        MapUsers(access.MapGroup("/users"));
        MapPlatformRoleAssignments(access.MapGroup("/role-assignments"));
        MapInvitations(access.MapGroup("/invitations"));
        MapPersonMerges(access.MapGroup("/person-merges"));

        access.MapPost("/persons/verify", async (ManualVerificationRequest request, ManualVerification service, CancellationToken cancellationToken) =>
                Problems.From(await service.VerifyAsync(request, cancellationToken)))
            .RequirePolicy(Policies.AccountSupport)
            .WithName("VerifyMobileManually")
            .Produces<VerifiedPersonResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);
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

        users.MapPost("/{id:long}/reset-code", async (long id, Accounts accounts, CancellationToken cancellationToken) =>
                Problems.From(await accounts.IssueResetCodeAsync(id, cancellationToken)))
            .RequirePolicy(Policies.AccountSupport)
            .WithName("IssueResetCode")
            .Produces<IssuedCodeResponse>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        users.MapPost("/{id:long}/building-limit", async (long id, BuildingLimitRequest request, Accounts accounts, CancellationToken cancellationToken) =>
                Problems.From(await accounts.SetBuildingLimitAsync(id, request.MaxBuildings, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("SetBuildingLimit")
            .Produces<UserSummary>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>Merges of verified persons, confirmed by the person in the bot, decided by the administrator (ADR 0021
    /// point 9; step T.3c).</summary>
    private static void MapPersonMerges(RouteGroupBuilder merges)
    {
        merges.MapGet("/", async (PersonMergeStatus? status, PersonMerges service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListAsync(status, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("ListPersonMerges")
            .Produces<IReadOnlyList<PersonMergeItem>>()
            .ProducesProblem(StatusCodes.Status403Forbidden);

        merges.MapPost("/{id:long}/approve", async (long id, IRequestContext request, PersonMerges service, CancellationToken cancellationToken) =>
                NoContent(await service.ApproveAsync(id, request.UserId!.Value, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("ApprovePersonMerge")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        merges.MapPost("/{id:long}/refuse", async (long id, IRequestContext request, PersonMerges service, CancellationToken cancellationToken) =>
                NoContent(await service.RefuseAsync(id, request.UserId!.Value, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("RefusePersonMerge")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    /// <summary>The signed-in verified person's invitations (ADR 0021 point 4; R-0023 FR-7). Accepting refreshes the
    /// session, whose stamp the membership change renewed, so the user stays signed in with their new roles.</summary>
    private static void MapInvitations(RouteGroupBuilder invitations)
    {
        invitations.MapGet("/", async (IRequestContext request, Invitations service, CancellationToken cancellationToken) =>
                Problems.From(await service.ListAsync(request.UserId!.Value, cancellationToken)))
            .RequirePolicy(Policies.Authenticated)
            .WithName("ListInvitations")
            .Produces<IReadOnlyList<InvitationItem>>()
            .ProducesProblem(StatusCodes.Status409Conflict);

        invitations.MapPost("/{partyId:long}/accept", async (
                long partyId,
                HttpContext context,
                IRequestContext request,
                Invitations service,
                UserManager<UserAccount> users,
                SignInManager<UserAccount> signIn,
                CancellationToken cancellationToken) =>
            {
                var result = await service.AcceptAsync(request.UserId!.Value, partyId, cancellationToken);
                if (result.IsSuccess && await users.GetUserAsync(context.User) is { } user)
                {
                    await signIn.RefreshSignInAsync(user);
                }

                return Problems.From(result);
            })
            .RequirePolicy(Policies.Authenticated)
            .WithName("AcceptInvitation")
            .Produces<AcceptInvitationResponse>()
            .ProducesProblem(StatusCodes.Status409Conflict);

        invitations.MapPost("/{partyId:long}/decline", async (long partyId, IRequestContext request, Invitations service, CancellationToken cancellationToken) =>
                NoContent(await service.DeclineAsync(request.UserId!.Value, partyId, cancellationToken)))
            .RequirePolicy(Policies.Authenticated)
            .WithName("DeclineInvitation")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    /// <summary>Administrator assignments to accounts, on the platform (<see cref="Policies.Administration"/>).</summary>
    private static void MapPlatformRoleAssignments(RouteGroupBuilder assignments)
    {
        assignments.MapGet("/", async (long? userId, RoleAssignments service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListAsync(userId, null, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("ListRoleAssignments")
            .Produces<IReadOnlyList<RoleAssignmentItem>>()
            .ProducesProblem(StatusCodes.Status403Forbidden);

        assignments.MapPost("/", async (AssignRoleRequest request, RoleAssignments service, CancellationToken cancellationToken) =>
                Problems.From(await service.AssignAsync(request, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("AssignRole")
            .Produces<RoleAssignmentItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        MapEndRoleAssignment(assignments, Policies.Administration, "");
    }

    /// <summary>Auditor assignments to the building's records, by its manager (<see cref="Policies.BuildingConfiguration"/>;
    /// owner's decision at the start of step T.3a).</summary>
    internal static void MapBuildingRoleAssignments(RouteGroupBuilder assignments)
    {
        assignments.MapGet("/", async (long? partyId, RoleAssignments service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListAsync(null, partyId, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("ListBuildingRoleAssignments")
            .Produces<IReadOnlyList<RoleAssignmentItem>>()
            .ProducesProblem(StatusCodes.Status403Forbidden);

        assignments.MapPost("/", async (AssignBuildingRoleRequest request, RoleAssignments service, CancellationToken cancellationToken) =>
                Problems.From(await service.AssignInBuildingAsync(request, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("AssignBuildingRole")
            .Produces<RoleAssignmentItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        MapEndRoleAssignment(assignments, Policies.BuildingConfiguration, "Building");
    }

    private static void MapEndRoleAssignment(RouteGroupBuilder assignments, string policy, string namePrefix) =>
        assignments.MapPost("/{id:long}/end", async (long id, EndRoleAssignmentRequest request, RoleAssignments service, CancellationToken cancellationToken) =>
                Problems.From(await service.EndAsync(id, request, cancellationToken)))
            .RequirePolicy(policy)
            .WithName($"End{namePrefix}RoleAssignment")
            .Produces<RoleAssignmentItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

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
