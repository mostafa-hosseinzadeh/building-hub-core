using System.Globalization;
using System.Security.Claims;
using System.Text;
using BuildingHub.Api.Access;
using BuildingHub.Api.Hosting;
using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Application.Messaging;
using BuildingHub.Application.Tenancy;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Errors;
using BuildingHub.Infrastructure.Access;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using QRCoder;

namespace BuildingHub.Api.Endpoints;

/// <summary>Login, logout, the session and TOTP enrolment (R-0003).</summary>
internal static class AccessEndpoints
{
    private const int RecoveryCodeCount = 10;

    /// <summary>A hash checked when the login is unknown, so the answer takes as long as for a real account.</summary>
    private static readonly Lazy<string> DummyHash = new(() => new PasswordHasher<UserAccount>().HashPassword(new UserAccount(), Guid.NewGuid().ToString()));

    public static RouteGroupBuilder MapAccessEndpoints(this RouteGroupBuilder api)
    {
        var access = api.MapGroup("/access").WithTags("Access");

        access.MapGet("/session", GetSessionAsync)
            .AllowAnonymous()
            .WithName("GetSession")
            .Produces<SessionResponse>();

        access.MapPost("/session/login", LoginAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingPolicies.Sensitive)
            .WithName("Login")
            .Produces<LoginResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status423Locked);

        access.MapPost("/session/totp", TotpLoginAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingPolicies.Sensitive)
            .WithName("LoginWithTotp")
            .Produces<LoginResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status423Locked);

        access.MapPost("/session/approvals", RequestSignInApprovalAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingPolicies.Sensitive)
            .WithName("RequestSignInApproval")
            .Produces<ApprovalResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status423Locked)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status502BadGateway);

        access.MapGet("/session/approvals/{id:long}", GetSignInApprovalAsync)
            .AllowAnonymous()
            .WithName("GetSignInApproval")
            .Produces<ApprovalResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        access.MapPost("/session/approvals/{id:long}/complete", CompleteSignInApprovalAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingPolicies.Sensitive)
            .WithName("CompleteSignInApproval")
            .Produces<LoginResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status423Locked);

        access.MapPost("/session/logout", async (SignInManager<UserAccount> signIn, AuditLog audit, IAppDb db, CancellationToken cancellationToken) =>
            {
                audit.Record("access.logout", nameof(UserAccount), signIn.Context.User.FindFirstValue(ClaimTypes.NameIdentifier));
                await db.SaveAsync(cancellationToken);
                await signIn.SignOutAsync();
                return TypedResults.NoContent();
            })
            .RequireAuthorization(Policies.SignedIn)
            .WithName("Logout")
            .Produces(StatusCodes.Status204NoContent);

        access.MapPost("/account/totp/setup", SetUpTotpAsync)
            .RequireAuthorization(Policies.SignedIn)
            .WithName("SetUpTotp")
            .Produces<TotpSetupResponse>()
            .ProducesProblem(StatusCodes.Status409Conflict);

        access.MapPost("/account/totp/enable", EnableTotpAsync)
            .RequireAuthorization(Policies.SignedIn)
            .RequireRateLimiting(RateLimitingPolicies.Sensitive)
            .WithName("EnableTotp")
            .Produces<TotpEnableResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return access;
    }

    private static async Task<IResult> GetSessionAsync(
        HttpContext context,
        IAntiforgery antiforgery,
        UserManager<UserAccount> users,
        PasswordResetEmails resetEmails,
        UserRoles userRoles,
        Installation installation,
        MobileVerification verification,
        Approvals approvals,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        var user = context.User;
        var token = antiforgery.GetAndStoreTokens(context).RequestToken ?? "";
        var setupRequired = await installation.IsWizardOpenAsync(TenancyEndpoints.WizardEnabled(configuration), cancellationToken);
        var account = user.Identity?.IsAuthenticated == true ? await users.GetUserAsync(user) : null;
        if (account is null)
        {
            return TypedResults.Ok(new SessionResponse(false, null, null, [], [], false, setupRequired, token, null, resetEmails.IsAvailable));
        }

        var roles = user.FindAll(ClaimTypes.Role)
            .Select(c => Enum.TryParse<Contracts.Access.Role>(c.Value, out var role) ? role : (Contracts.Access.Role?)null)
            .OfType<Contracts.Access.Role>()
            .ToList();
        var buildings = await userRoles.GetBuildingsAsync(account.Id, cancellationToken);
        return TypedResults.Ok(new SessionResponse(
            true,
            long.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!, CultureInfo.InvariantCulture),
            user.FindFirstValue(AccessClaims.DisplayName),
            roles,
            [.. buildings.Select(b => new SessionBuilding(b.TenantId, b.Route, b.Name, Enum.Parse<Contracts.Tenancy.BuildingStatus>(b.Status.ToString())))],
            user.HasClaim(AccessClaims.Totp, AccessClaims.EnrolmentRequired),
            setupRequired,
            token,
            AccountEndpoints.Preferences(account),
            resetEmails.IsAvailable,
            await verification.IsRequiredAsync(account.Id, cancellationToken),
            await verification.BotLinkAsync(cancellationToken),
            await approvals.IsAvailableAsync(account.Id, cancellationToken)));
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        UserManager<UserAccount> users,
        SignInManager<UserAccount> signIn,
        Approvals approvals,
        AuditLog audit,
        IAppDb db,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var user = await FindByLoginAsync(users, request.Login);
        if (user is null)
        {
            users.PasswordHasher.VerifyHashedPassword(new UserAccount(), DummyHash.Value, request.Password ?? "");
        }

        if (user is null || string.IsNullOrEmpty(request.Password))
        {
            audit.Record("access.login_failed", nameof(UserAccount), user?.Id, new { Reason = user is null ? "unknown_login" : "empty_password" }, user?.Id);
            await db.SaveAsync(cancellationToken);
            return Problems.Of(ErrorCodes.InvalidCredentials, "The login or password is wrong.");
        }

        await ForgetStaleFailuresAsync(users, user, clock);
        var result = await signIn.PasswordSignInAsync(user, request.Password, isPersistent: false, lockoutOnFailure: true);
        if (result.Succeeded)
        {
            var outcome = await NeedsTotpEnrolmentAsync(signIn, user) ? LoginOutcome.TotpEnrolmentRequired : LoginOutcome.SignedIn;
            user.LastSignInAt = clock.GetUtcNow();
            audit.Record("access.login_succeeded", nameof(UserAccount), user.Id, new { Outcome = outcome.ToString() }, user.Id);
            await db.SaveAsync(cancellationToken);
            return TypedResults.Ok(new LoginResponse(outcome));
        }

        if (result.RequiresTwoFactor)
        {
            audit.Record("access.login_password_accepted", nameof(UserAccount), user.Id, null, user.Id);
            await db.SaveAsync(cancellationToken);
            var approvable = !user.PasswordSetThroughBot && await approvals.IsAvailableAsync(user.Id, cancellationToken);
            return TypedResults.Ok(new LoginResponse(LoginOutcome.TotpRequired, approvable));
        }

        return await RecordFailureAsync(users, user, result, "password", audit, db, clock, cancellationToken);
    }

    private static async Task<IResult> TotpLoginAsync(
        TotpLoginRequest request,
        UserManager<UserAccount> users,
        BuildingHubSignInManager signIn,
        Approvals approvals,
        AuditLog audit,
        IAppDb db,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (await FindStepAsync(signIn, approvals, cancellationToken) is not { User: var user })
        {
            return StepExpired();
        }

        await ForgetStaleFailuresAsync(users, user, clock);
        SignInResult result;
        string method;
        if (!string.IsNullOrWhiteSpace(request.RecoveryCode))
        {
            method = "recovery_code";
            result = await signIn.TwoFactorRecoveryCodeSignInAsync(request.RecoveryCode.Replace(" ", "", StringComparison.Ordinal).Trim());
        }
        else
        {
            method = "totp";
            result = await signIn.TwoFactorAuthenticatorSignInAsync(NormalizeCode(request.Code), isPersistent: false, rememberClient: false);
        }

        if (result.Succeeded)
        {
            user.LastSignInAt = clock.GetUtcNow();
            user.PasswordSetThroughBot = false;
            audit.Record("access.login_succeeded", nameof(UserAccount), user.Id, new { Method = method }, user.Id);
            await db.SaveAsync(cancellationToken);
            return TypedResults.Ok(new LoginResponse(LoginOutcome.SignedIn));
        }

        return await RecordFailureAsync(users, user, result, method, audit, db, clock, cancellationToken);
    }

    /// <summary>Asks for this sign-in to be approved in the bot instead of with a code (R-0021 FR-16). Only a sign-in with a
    /// password the bot did not set: otherwise the chat alone would open the account (R-0003 FR-11, R-0021 AC-14).</summary>
    private static async Task<IResult> RequestSignInApprovalAsync(
        HttpContext context,
        BuildingHubSignInManager signIn,
        Approvals approvals,
        CancellationToken cancellationToken)
    {
        if (await FindStepAsync(signIn, approvals, cancellationToken) is not { } step)
        {
            return StepExpired();
        }

        if (!step.Approvable)
        {
            return Problems.Of(ErrorCodes.ApprovalUnavailable);
        }

        var requested = await approvals.RequestSignInAsync(step.User.Id, step.Id, context.Request.Headers.UserAgent, cancellationToken);
        if (requested.IsSuccess)
        {
            // The step lasts as long as the request, however late in it the request was made.
            await signIn.ExtendStepAsync(step, Domain.Access.ApprovalRequest.Lifetime + Domain.Access.ApprovalRequest.UseWithin);
        }

        return Problems.From(requested);
    }

    private static async Task<IResult> GetSignInApprovalAsync(long id, BuildingHubSignInManager signIn, Approvals approvals, CancellationToken cancellationToken) =>
        await signIn.GetStepAsync() is { } step
            ? Problems.From(await approvals.GetAsync(id, step.User.Id, step.Id, cancellationToken))
            : StepExpired();

    /// <summary>Signs in with an approval given in the bot, which is used up (R-0021 AC-13).</summary>
    private static async Task<IResult> CompleteSignInApprovalAsync(
        long id,
        BuildingHubSignInManager signIn,
        Approvals approvals,
        AuditLog audit,
        IAppDb db,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (await FindStepAsync(signIn, approvals, cancellationToken) is not { } step)
        {
            return StepExpired();
        }

        if (!step.Approvable)
        {
            return Problems.Of(ErrorCodes.ApprovalInvalid);
        }

        var binding = new Domain.Access.ApprovalBinding(step.User.Id, step.Id, Domain.Access.ApprovalPurpose.SignIn);
        if (await approvals.UseAsync(id, binding, cancellationToken) is { } refused)
        {
            return Problems.From([refused]);
        }

        await signIn.SignInWithApprovalAsync(step);
        step.User.LastSignInAt = clock.GetUtcNow();
        audit.Record("access.login_succeeded", nameof(UserAccount), step.User.Id, new { Method = "approval" }, step.User.Id);
        await db.SaveAsync(cancellationToken);
        return TypedResults.Ok(new LoginResponse(LoginOutcome.SignedIn));
    }

    /// <summary>The sign-in waiting for its second step. One rejected in the bot is over, for a code too (R-0021 FR-16).</summary>
    private static async Task<SignInStep?> FindStepAsync(BuildingHubSignInManager signIn, Approvals approvals, CancellationToken cancellationToken)
    {
        var step = await signIn.GetStepAsync();
        if (step is null || !await approvals.IsRejectedAsync(step.User.Id, step.Id, cancellationToken))
        {
            return step;
        }

        await signIn.EndStepAsync();
        return null;
    }

    private static IResult StepExpired() => Problems.Of(ErrorCodes.TotpLoginExpired, "Enter the password again.");

    private static async Task<IResult> SetUpTotpAsync(
        HttpContext context,
        UserManager<UserAccount> users,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        var user = await users.GetUserAsync(context.User);
        if (user is null)
        {
            return Problems.Of(ErrorCodes.Unauthorized);
        }

        if (user.TwoFactorEnabled)
        {
            return Problems.Of(ErrorCodes.TotpAlreadyEnabled, "TOTP is already enabled.");
        }

        var key = await users.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            await users.ResetAuthenticatorKeyAsync(user);
            key = await users.GetAuthenticatorKeyAsync(user) ?? throw new InvalidOperationException("No authenticator key was created.");
        }

        var issuer = configuration["App:TotpIssuer"] is { Length: > 0 } configured ? configured : "BuildingHub";
        var uri = string.Create(
            CultureInfo.InvariantCulture,
            $"otpauth://totp/{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(user.UserName ?? user.PhoneNumber ?? "")}?secret={key}&issuer={Uri.EscapeDataString(issuer)}&digits=6");
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(uri, QRCodeGenerator.ECCLevel.M);
        var svg = new SvgQRCode(data).GetGraphic(4);
        return TypedResults.Ok(new TotpSetupResponse(FormatKey(key), uri, svg));
    }

    private static async Task<IResult> EnableTotpAsync(
        TotpEnableRequest request,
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
            return Problems.Of(ErrorCodes.Unauthorized);
        }

        if (user.TwoFactorEnabled)
        {
            return Problems.Of(ErrorCodes.TotpAlreadyEnabled, "TOTP is already enabled.");
        }

        var valid = await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, NormalizeCode(request.Code));
        if (!valid)
        {
            return Problems.Of(ErrorCodes.TotpInvalid, "The code is wrong. Check the time on the phone.");
        }

        await users.SetTwoFactorEnabledAsync(user, true);
        var codes = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount) ?? [];
        audit.Record("access.totp_enabled", nameof(UserAccount), user.Id);
        await db.SaveAsync(cancellationToken);
        // Re-issue the session without the enrolment claim.
        await signIn.RefreshSignInAsync(user);
        return TypedResults.Ok(new TotpEnableResponse([.. codes]));
    }

    private static Task<UserAccount?> FindByLoginAsync(UserManager<UserAccount> users, string? login) =>
        UserAccountService.FindUserByLoginAsync(users, login, CancellationToken.None);

    /// <summary>Failures count towards lockout only within the lockout window (R-0003 AC-4: 5 failures in 15 minutes).</summary>
    private static async Task ForgetStaleFailuresAsync(UserManager<UserAccount> users, UserAccount user, TimeProvider clock)
    {
        if (user.AccessFailedCount > 0 && user.LastFailedLoginAt < clock.GetUtcNow() - AccessSetup.LockoutWindow)
        {
            await users.ResetAccessFailedCountAsync(user);
        }
    }

    private static async Task<bool> NeedsTotpEnrolmentAsync(SignInManager<UserAccount> signIn, UserAccount user)
    {
        var principal = await signIn.CreateUserPrincipalAsync(user);
        return principal.HasClaim(AccessClaims.Totp, AccessClaims.EnrolmentRequired);
    }

    private static async Task<IResult> RecordFailureAsync(
        UserManager<UserAccount> users,
        UserAccount user,
        SignInResult result,
        string method,
        AuditLog audit,
        IAppDb db,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        user.LastFailedLoginAt = clock.GetUtcNow();
        await users.UpdateAsync(user);

        if (result.IsLockedOut)
        {
            audit.Record("access.locked_out", nameof(UserAccount), user.Id, new { Method = method }, user.Id);
            await db.SaveAsync(cancellationToken);
            return Problems.Of(ErrorCodes.LockedOut, "Too many failed attempts. Try again in 15 minutes.");
        }

        audit.Record("access.login_failed", nameof(UserAccount), user.Id, new { Method = method, user.AccessFailedCount }, user.Id);
        await db.SaveAsync(cancellationToken);
        return method == "password"
            ? Problems.Of(ErrorCodes.InvalidCredentials, "The login or password is wrong.")
            : Problems.Of(ErrorCodes.TotpInvalid, "The code is wrong.");
    }

    private static string NormalizeCode(string? code) => Domain.Access.AccountRules.NormalizeCode(code);

    private static string FormatKey(string key)
    {
        var text = new StringBuilder();
        for (var i = 0; i < key.Length; i += 4)
        {
            text.Append(key.AsSpan(i, Math.Min(4, key.Length - i))).Append(' ');
        }

        return text.ToString().TrimEnd().ToLowerInvariant();
    }
}
