using BuildingHub.Api.Access;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BuildingHub.Integration.Tests.Access;

/// <summary>
/// Session, TOTP and antiforgery cookies are Secure <c>__Host-</c> cookies everywhere but Development, where they
/// follow the request so the local stack works over plain HTTP (owner's approval, 2026-12-14).
/// </summary>
public sealed class CookieSecurityTests
{
    private static ServiceProvider Build(bool development) =>
        new ServiceCollection().AddLogging().AddBuildingHubAccess(development).BuildServiceProvider();

    [Fact]
    public void Outside_development_cookies_are_secure_host_cookies()
    {
        using var services = Build(development: false);
        var session = services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
        var twoFactor = services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.TwoFactorUserIdScheme);
        var antiforgery = services.GetRequiredService<IOptions<AntiforgeryOptions>>().Value;

        Assert.Equal(("__Host-bh-session", CookieSecurePolicy.Always), (session.Cookie.Name, session.Cookie.SecurePolicy));
        Assert.Equal(("__Host-bh-2fa", CookieSecurePolicy.Always), (twoFactor.Cookie.Name, twoFactor.Cookie.SecurePolicy));
        Assert.Equal(("__Host-bh-af", CookieSecurePolicy.Always), (antiforgery.Cookie.Name, antiforgery.Cookie.SecurePolicy));
    }

    [Fact]
    public void In_development_cookies_follow_the_request_without_the_host_prefix()
    {
        using var services = Build(development: true);
        var session = services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
        var antiforgery = services.GetRequiredService<IOptions<AntiforgeryOptions>>().Value;

        Assert.Equal(("bh-session", CookieSecurePolicy.SameAsRequest), (session.Cookie.Name, session.Cookie.SecurePolicy));
        Assert.Equal(("bh-af", CookieSecurePolicy.SameAsRequest), (antiforgery.Cookie.Name, antiforgery.Cookie.SecurePolicy));
        Assert.Equal(SameSiteMode.Strict, session.Cookie.SameSite);
        Assert.True(session.Cookie.HttpOnly);
    }
}
