using BuildingHub.Application.Common;
using BuildingHub.Domain.Access;
using BuildingHub.Infrastructure.Access;
using BuildingHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace BuildingHub.Api.Access;

/// <summary>ASP.NET Core Identity with same-site cookies, lockout and TOTP (ADR 0013, docs/security/README.md).</summary>
internal static class AccessSetup
{
    public const string AntiforgeryHeader = "X-CSRF";
    public static readonly TimeSpan LockoutWindow = TimeSpan.FromMinutes(15);
    private const string SignedInAtItem = "bh.signed_in_at";

    /// <summary>The cookie's own id for the browser session, or for the sign-in waiting for its second step. An approval in
    /// the bot is bound to it (R-0021 FR-16).</summary>
    internal const string SessionIdItem = "bh.session_id";
    private static readonly TimeSpan AbsoluteSessionLifetime = TimeSpan.FromDays(7);

    /// <summary>
    /// Adds sign-in, sessions, antiforgery and authorization. Cookies are Secure with the <c>__Host-</c> prefix (ASVS
    /// V3.4). Only in Development do they follow the request, so the local stack works over plain HTTP: browsers refuse
    /// a <c>__Host-</c> cookie that is not Secure, so there the prefix is dropped too (owner's approval, 2026-12-14).
    /// </summary>
    public static IServiceCollection AddBuildingHubAccess(this IServiceCollection services, bool development = false)
    {
        var cookies = new CookieRules(development);
        services.AddHttpContextAccessor();
        services.AddScoped<IRequestContext, RequestContext>();

        // Registered first: AddIdentityCore adds its own validator only when none is registered.
        services.AddScoped<IUserValidator<UserAccount>, AccountValidator>();
        services.AddIdentityCore<UserAccount>(options =>
            {
                // Length and the common-password list instead of composition rules (ASVS V6).
                options.Password.RequiredLength = AccountRules.PasswordMinLength;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredUniqueChars = 1;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = LockoutWindow;
                options.Lockout.AllowedForNewUsers = true;
                options.User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyz0123456789._-";
                options.User.RequireUniqueEmail = false;
            })
            .AddEntityFrameworkStores<BuildingHubDbContext>()
            .AddSignInManager<BuildingHubSignInManager>()
            .AddDefaultTokenProviders()
            .AddClaimsPrincipalFactory<BuildingHubClaimsFactory>()
            .AddPasswordValidator<CommonPasswordValidator>();

        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        services.ConfigureApplicationCookie(options =>
        {
            cookies.Configure(options, "bh-session");
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;
            options.Events.OnSigningIn = context =>
            {
                context.Properties.Items.TryAdd(SignedInAtItem, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture));
                context.Properties.Items.TryAdd(SessionIdItem, Guid.NewGuid().ToString("N"));
                return Task.CompletedTask;
            };
            options.Events.OnValidatePrincipal = async context =>
            {
                // Sliding renewal never extends a session past seven days from the original sign-in.
                if (context.Properties.Items.TryGetValue(SignedInAtItem, out var value)
                    && long.TryParse(value, out var seconds)
                    && DateTimeOffset.FromUnixTimeSeconds(seconds) + AbsoluteSessionLifetime < DateTimeOffset.UtcNow)
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                    return;
                }

                RequestContext.SetSession(context.HttpContext, context.Properties);
                await SecurityStampValidator.ValidatePrincipalAsync(context);
            };
        });
        services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorUserIdScheme, options =>
        {
            cookies.Configure(options, "bh-2fa");
            options.ExpireTimeSpan = TimeSpan.FromMinutes(5);
            options.Events.OnSigningIn = BuildingHubSignInManager.OnStepStarting;
        });
        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.FromMinutes(1));

        services.AddAntiforgery(options =>
        {
            options.HeaderName = AntiforgeryHeader;
            options.Cookie.Name = cookies.Name("bh-af");
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = cookies.SecurePolicy;
        });

        services.AddAuthorization(options => options.AddBuildingHubPolicies());
        services.AddSingleton<IAuthorizationHandler, TotpCompleteRequirement>();
        services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationMiddlewareResultHandler, ProblemAuthorizationResultHandler>();
        return services;
    }

    private sealed record CookieRules(bool Development)
    {
        public CookieSecurePolicy SecurePolicy => Development ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;

        public string Name(string name) => Development ? name : "__Host-" + name;

        public void Configure(CookieAuthenticationOptions options, string name) => ConfigureCookie(options, Name(name), SecurePolicy);
    }

    private static void ConfigureCookie(CookieAuthenticationOptions options, string name, CookieSecurePolicy securePolicy)
    {
        options.Cookie.Name = name;
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = securePolicy;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.Path = "/";
        // The API answers with problems; never redirect to a login page.
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    }
}
