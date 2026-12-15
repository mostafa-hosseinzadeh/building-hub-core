using System.Collections.Concurrent;
using System.Net;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.People;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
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

    [Fact]
    [Trait("Test", "phone change audit")]
    public async Task The_administrator_changes_a_residents_phone_and_the_change_is_audited_masked()
    {
        using var manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        var person = (await manager.PostOkAsync<SavePartyResponse>(People.PeopleData.Parties, People.PeopleData.Real("Sample Mover", "0912 000 0301"))).Party;
        var invitation = await admin.PostOkAsync<IssuedCodeResponse>("access/users", new CreateUserRequest("Sample Mover", "0912 000 0301", null, null));

        using var byManager = await manager.PostAsync($"access/users/{invitation.UserId}/phone", new ChangePhoneRequest("0912 000 0302"));
        await ApiClient.AssertProblemAsync(byManager, HttpStatusCode.Forbidden, "access.forbidden_role");
        var changed = await admin.PostOkAsync<UserSummary>($"access/users/{invitation.UserId}/phone", new ChangePhoneRequest("0912 000 0302"));

        Assert.Equal("+989120000302", changed.Phone);
        // The building keeps the mobile it recorded (ADR 0021, revised).
        Assert.Equal("+989120000301", (await manager.GetOkAsync<PartySummary>($"buildings/sample-tower/people/parties/{person.Id}")).Mobile);
        var audit = await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().AsNoTracking().SingleAsync(e => e.Action == "access.phone_changed"));
        Assert.Equal("Administrator", audit.ActingRole);
        Assert.Equal(Domain.Audit.AuditChannel.Web, audit.Channel);
        Assert.Equal(invitation.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture), audit.EntityId);
        var changes = System.Text.Json.JsonDocument.Parse(audit.Changes!).RootElement;
        Assert.Equal("…0301", changes.GetProperty("before").GetString());
        Assert.Equal("…0302", changes.GetProperty("after").GetString());
        Assert.DoesNotContain("9120000", audit.Changes, StringComparison.Ordinal);

        using var taken = await admin.PostAsync($"access/users/{invitation.UserId}/phone", new ChangePhoneRequest("+98 912 000 0001"));
        Assert.Equal("access.phone_taken", (await ApiClient.AssertProblemAsync(taken, HttpStatusCode.BadRequest, "validation.invalid_request"))
            .GetProperty("errors")[0].GetProperty("code").GetString());
    }

    [Fact]
    public async Task Only_the_administrator_changes_phones_until_step_t3()
    {
        var setup = await _host.WithDbAsync(db => db.Users.AsNoTracking().Where(u => u.UserName == "admin" || u.UserName == "manager").ToDictionaryAsync(u => u.UserName!, u => u.Id));
        using var manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);

        using var own = await manager.PostAsync($"access/users/{setup["manager"]}/phone", new ChangePhoneRequest("0912 000 0399"));
        await ApiClient.AssertProblemAsync(own, HttpStatusCode.Forbidden, "access.forbidden_role");
        using var ofAdmin = await manager.PostAsync($"access/users/{setup["admin"]}/phone", new ChangePhoneRequest("0912 000 0399"));
        await ApiClient.AssertProblemAsync(ofAdmin, HttpStatusCode.Forbidden, "access.forbidden_role");

        var changed = await admin.PostOkAsync<UserSummary>($"access/users/{setup["manager"]}/phone", new ChangePhoneRequest("0912 000 0399"));
        Assert.Equal("+989120000399", changed.Phone);
        var audit = await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().AsNoTracking().OrderBy(e => e.Id).LastAsync(e => e.Action == "access.phone_changed"));
        Assert.Equal("Administrator", audit.ActingRole);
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
