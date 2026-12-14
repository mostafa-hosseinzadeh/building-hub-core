using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Integration.Tests.Access;

/// <summary>Login, TOTP enrolment, lockout and antiforgery (R-0003).</summary>
public sealed class LoginTests(DatabaseFixture database) : IAsyncLifetime
{
    private AppHost _host = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        await SetupData.RunAsync(_host);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    [Trait("AC", "R-0003.AC-1")]
    public async Task A_manager_without_totp_must_enrol_before_anything_else()
    {
        using var client = _host.CreateClient();

        Assert.Equal(LoginOutcome.TotpEnrolmentRequired, await client.LoginAsync("manager", SetupData.ManagerPassword));
        var session = await client.GetSessionAsync();
        Assert.True(session.TotpEnrolmentRequired);
        Assert.Equal(SetupData.Route, Assert.Single(session.Buildings).Route);
        await ApiClient.AssertProblemAsync(await client.GetAsync("buildings/sample-tower"), HttpStatusCode.Forbidden, "access.totp_enrolment_required");

        var codes = await EnrolAsync(client);

        Assert.Equal(10, codes.Count);
        Assert.False((await client.GetSessionAsync()).TotpEnrolmentRequired);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("buildings/sample-tower")).StatusCode);
        Assert.Contains(Role.Manager, (await client.GetOkAsync<BuildingSessionResponse>("buildings/sample-tower/access/session")).Roles);
    }

    [Fact]
    public async Task After_enrolment_login_needs_the_totp_code()
    {
        using var client = _host.CreateClient();
        await client.LoginAsync("manager", SetupData.ManagerPassword);
        var key = (await client.PostOkAsync<TotpSetupResponse>("access/account/totp/setup", null)).SharedKey;
        await client.PostOkAsync<TotpEnableResponse>("access/account/totp/enable", new TotpEnableRequest(Totp.Code(key, DateTimeOffset.UtcNow)));
        await client.LogoutAsync();

        Assert.Equal(LoginOutcome.TotpRequired, await client.LoginAsync("manager", SetupData.ManagerPassword));
        Assert.False((await client.GetSessionAsync()).IsAuthenticated);
        var wrong = await client.PostAsync("access/session/totp", new TotpLoginRequest("000000", null));
        await ApiClient.AssertProblemAsync(wrong, HttpStatusCode.Unauthorized, "access.totp_invalid");

        var signedIn = await client.PostOkAsync<LoginResponse>("access/session/totp", new TotpLoginRequest(Totp.Code(key, DateTimeOffset.UtcNow.AddSeconds(30)), null));

        Assert.Equal(LoginOutcome.SignedIn, signedIn.Outcome);
        Assert.True((await client.GetSessionAsync()).IsAuthenticated);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("buildings/sample-tower")).StatusCode);
    }

    [Fact]
    public async Task A_recovery_code_replaces_the_totp_code_once()
    {
        using var client = _host.CreateClient();
        await client.LoginAsync("admin", SetupData.AdminPassword);
        var recovery = (await EnrolAsync(client))[0];
        await client.LogoutAsync();

        await client.LoginAsync("admin", SetupData.AdminPassword);
        await client.PostOkAsync<LoginResponse>("access/session/totp", new TotpLoginRequest(null, recovery));
        await client.GetSessionAsync();
        await client.LogoutAsync();
        await client.LoginAsync("admin", SetupData.AdminPassword);
        var reused = await client.PostAsync("access/session/totp", new TotpLoginRequest(null, recovery));

        await ApiClient.AssertProblemAsync(reused, HttpStatusCode.Unauthorized, "access.totp_invalid");
    }

    [Fact]
    public async Task The_phone_number_works_as_the_login_in_any_digits()
    {
        using var client = _host.CreateClient();

        Assert.Equal(LoginOutcome.TotpEnrolmentRequired, await client.LoginAsync("۰۹۱۲ ۰۰۰ ۰۰۰۲", SetupData.ManagerPassword));
    }

    [Fact]
    public async Task A_wrong_password_or_unknown_login_gives_the_same_error()
    {
        using var client = _host.CreateClient();

        var wrong = await client.PostAsync("access/session/login", new LoginRequest("manager", "not-the-password"));
        var unknown = await client.PostAsync("access/session/login", new LoginRequest("nobody", "not-the-password"));

        await ApiClient.AssertProblemAsync(wrong, HttpStatusCode.Unauthorized, "access.invalid_credentials");
        await ApiClient.AssertProblemAsync(unknown, HttpStatusCode.Unauthorized, "access.invalid_credentials");
    }

    [Fact]
    [Trait("AC", "R-0003.AC-4")]
    public async Task Five_failures_in_fifteen_minutes_lock_the_account_and_are_audited()
    {
        using var client = _host.CreateClient();
        for (var i = 0; i < 4; i++)
        {
            await ApiClient.AssertProblemAsync(
                await client.PostAsync("access/session/login", new LoginRequest("manager", "wrong-password-" + i)),
                HttpStatusCode.Unauthorized,
                "access.invalid_credentials");
        }

        var fifth = await client.PostAsync("access/session/login", new LoginRequest("manager", "wrong-password-5"));
        var withRightPassword = await client.PostAsync("access/session/login", new LoginRequest("manager", SetupData.ManagerPassword));

        await ApiClient.AssertProblemAsync(fifth, HttpStatusCode.Locked, "access.locked_out");
        await ApiClient.AssertProblemAsync(withRightPassword, HttpStatusCode.Locked, "access.locked_out");
        var lockoutEnd = await _host.WithDbAsync(db => db.Users.Where(u => u.UserName == "manager").Select(u => u.LockoutEnd).SingleAsync());
        Assert.InRange(lockoutEnd!.Value - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15));
        var actions = await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().OrderBy(e => e.Id).Select(e => e.Action).ToListAsync());
        Assert.Equal(4, actions.Count(a => a == "access.login_failed"));
        Assert.Equal(2, actions.Count(a => a == "access.locked_out"));
    }

    [Fact]
    public async Task Failures_older_than_fifteen_minutes_do_not_count()
    {
        using var client = _host.CreateClient();
        for (var i = 0; i < 4; i++)
        {
            await client.PostAsync("access/session/login", new LoginRequest("manager", "wrong-password-" + i));
        }

        _host.Clock.Advance(TimeSpan.FromMinutes(16));
        var fifth = await client.PostAsync("access/session/login", new LoginRequest("manager", "wrong-password-5"));

        await ApiClient.AssertProblemAsync(fifth, HttpStatusCode.Unauthorized, "access.invalid_credentials");
        Assert.Equal(LoginOutcome.TotpEnrolmentRequired, await client.LoginAsync("manager", SetupData.ManagerPassword));
    }

    [Fact]
    public async Task A_post_without_the_antiforgery_header_is_refused()
    {
        using var client = _host.CreateClient();
        await client.GetSessionAsync();

        var response = await client.PostAsync("access/session/login", new LoginRequest("manager", SetupData.ManagerPassword), withAntiforgery: false);

        await ApiClient.AssertProblemAsync(response, HttpStatusCode.BadRequest, "access.antiforgery_failed");
    }

    [Fact]
    public async Task Session_cookies_are_http_only_secure_and_strict()
    {
        using var client = _host.CreateClient();
        await client.GetSessionAsync();

        var response = await client.PostAsync("access/session/login", new LoginRequest("manager", SetupData.ManagerPassword));

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("__Host-bh-session=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Anonymous_requests_get_401_problems()
    {
        using var client = _host.CreateClient();

        await ApiClient.AssertProblemAsync(await client.GetAsync("buildings/sample-tower"), HttpStatusCode.Unauthorized, "access.unauthenticated");
    }

    [Fact]
    public async Task The_totp_setup_offers_the_key_as_text_link_and_qr_code()
    {
        using var client = _host.CreateClient();
        await client.LoginAsync("manager", SetupData.ManagerPassword);

        var setup = await client.PostOkAsync<TotpSetupResponse>("access/account/totp/setup", null);

        Assert.Matches("^([a-z2-7]{4} )+[a-z2-7]{1,4}$", setup.SharedKey);
        Assert.StartsWith("otpauth://totp/BuildingHub:manager?secret=", setup.AuthenticatorUri, StringComparison.Ordinal);
        Assert.StartsWith("<svg", setup.QrCodeSvg.TrimStart().Replace("<?xml version=\"1.0\" encoding=\"UTF-8\"?>", "", StringComparison.Ordinal).TrimStart(), StringComparison.Ordinal);
    }

    private static async Task<IReadOnlyList<string>> EnrolAsync(ApiClient client)
    {
        var setup = await client.PostOkAsync<TotpSetupResponse>("access/account/totp/setup", null);
        var enabled = await client.PostOkAsync<TotpEnableResponse>("access/account/totp/enable", new TotpEnableRequest(Totp.Code(setup.SharedKey, DateTimeOffset.UtcNow)));
        await client.GetSessionAsync();
        return enabled.RecoveryCodes;
    }
}
