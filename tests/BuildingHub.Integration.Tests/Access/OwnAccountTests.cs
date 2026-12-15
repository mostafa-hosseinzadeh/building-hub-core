using System.Collections.Concurrent;
using System.Net;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BuildingHub.Integration.Tests.Access;

/// <summary>Password change, preferences and phone changes (R-0003 FR-6, FR-8, FR-9). Synthetic data only.</summary>
public sealed class OwnAccountTests(DatabaseFixture database) : IAsyncLifetime
{
    private AppHost _host = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        await SetupData.RunAsync(_host);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Users_change_their_password_with_the_current_one()
    {
        await StaffAccounts.CreateAsync(_host, "changer", null);
        using var client = await StaffAccounts.SignInAsync(_host, "changer", StaffAccounts.Password);

        using var wrong = await client.PostAsync("access/account/password", new ChangePasswordRequest("not-the-password", "changed-pass-3391-k"));
        var problem = await ApiClient.AssertProblemAsync(wrong, HttpStatusCode.BadRequest, "validation.invalid_request");
        Assert.Equal("currentPassword", problem.GetProperty("errors")[0].GetProperty("field").GetString());
        Assert.Equal("access.wrong_password", problem.GetProperty("errors")[0].GetProperty("code").GetString());
        using var common = await client.PostAsync("access/account/password", new ChangePasswordRequest(StaffAccounts.Password, "password123"));
        Assert.Equal("validation.password_too_common", (await ApiClient.AssertProblemAsync(common, HttpStatusCode.BadRequest, "validation.invalid_request"))
            .GetProperty("errors")[0].GetProperty("code").GetString());

        using var changed = await client.PostAsync("access/account/password", new ChangePasswordRequest(StaffAccounts.Password, "changed-pass-3391-k"));
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.True((await client.GetSessionAsync()).IsAuthenticated);
        using var other = _host.CreateClient();
        Assert.Equal(LoginOutcome.SignedIn, await other.LoginAsync("changer", "changed-pass-3391-k"));
    }

    [Fact]
    public async Task Preferences_are_kept_per_user_and_null_follows_the_building()
    {
        await StaffAccounts.CreateAsync(_host, "prefers", null);
        using var client = await StaffAccounts.SignInAsync(_host, "prefers", StaffAccounts.Password);
        Assert.Equal(new UserPreferences(null, null, null, null), await client.GetOkAsync<UserPreferences>("access/account/preferences"));

        var saved = await client.PostOkAsync<UserPreferences>("access/account/preferences", new UserPreferences(InterfaceLanguage.En, CurrencyUnit.Irr, DigitStyle.Persian, CalendarSystem.Gregorian));

        Assert.Equal(new UserPreferences(InterfaceLanguage.En, CurrencyUnit.Irr, DigitStyle.Persian, CalendarSystem.Gregorian), saved);
        Assert.Equal(saved, (await client.GetSessionAsync()).Preferences);
        using var anonymous = _host.CreateClient();
        Assert.Null((await anonymous.GetSessionAsync()).Preferences);
    }
}

/// <summary>Password reset by email (R-0003 FR-5, AC-2). Email goes to a recorder instead of an SMTP server.</summary>
public sealed class EmailResetTests(DatabaseFixture database) : IAsyncLifetime
{
    private readonly EmailRecorder _sent = new();
    private AppHost _host = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(
            database,
            new Dictionary<string, string?>
            {
                ["Email:From"] = "BuildingHub <noreply@example.org>",
                ["Email:Smtp:Host"] = "smtp.example.org",
                ["App:PublicBaseUrl"] = "https://hub.example.org",
            },
            services => services.Replace(ServiceDescriptor.Singleton<IEmailSender>(_sent)));
        await SetupData.RunAsync(_host);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_reset_link_sent_by_email_sets_a_new_password_once()
    {
        using var client = _host.CreateClient();
        Assert.True((await client.GetSessionAsync()).PasswordResetByEmail);

        using var requested = await client.PostAsync("access/password/forgot", new ForgotPasswordRequest("manager"));
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        using var unknown = await client.PostAsync("access/password/forgot", new ForgotPasswordRequest("nobody"));
        Assert.Equal(HttpStatusCode.Accepted, unknown.StatusCode);

        var message = await _sent.SingleAsync();
        Assert.Equal("manager@example.org", message.To);
        var link = message.Body.Split('\n').Select(l => l.Trim()).Single(l => l.StartsWith("https://hub.example.org/reset-password#", StringComparison.Ordinal));
        var fragment = new Uri(link).Fragment.TrimStart('#').Split('&').Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
        var request = new ResetPasswordRequest(long.Parse(fragment["user"], System.Globalization.CultureInfo.InvariantCulture), fragment["token"], "emailed-pass-4471-w");

        using var reset = await client.PostAsync("access/password/reset", request);
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        Assert.Equal(LoginOutcome.TotpEnrolmentRequired, await client.LoginAsync("manager", "emailed-pass-4471-w"));
        using var reused = await client.PostAsync("access/password/reset", request with { NewPassword = "another-pass-9012-e" });
        await ApiClient.AssertProblemAsync(reused, HttpStatusCode.BadRequest, "access.reset_link_invalid");
    }

    private sealed class EmailRecorder : IEmailSender
    {
        private readonly ConcurrentQueue<EmailMessage> _messages = new();

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            _messages.Enqueue(message);
            return Task.CompletedTask;
        }

        public async Task<EmailMessage> SingleAsync()
        {
            for (var i = 0; i < 100 && _messages.IsEmpty; i++)
            {
                await Task.Delay(50, TestContext.Current.CancellationToken);
            }

            return Assert.Single(_messages);
        }
    }
}

/// <summary>Without SMTP, "forgot password" points to a manager or administrator (R-0003 AC-2).</summary>
public sealed class EmailResetUnavailableTests(DatabaseFixture database) : IAsyncLifetime
{
    private AppHost _host = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        await SetupData.RunAsync(_host);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    [Trait("AC", "R-0003.AC-2")]
    public async Task Without_smtp_the_session_says_so_and_forgot_password_refers_to_reset_codes()
    {
        using var client = _host.CreateClient();

        Assert.False((await client.GetSessionAsync()).PasswordResetByEmail);
        using var refused = await client.PostAsync("access/password/forgot", new ForgotPasswordRequest("manager"));
        await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Conflict, "access.email_reset_unavailable");
    }
}
