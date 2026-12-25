using System.Net;
using System.Text;
using BuildingHub.Application.Messaging;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.Messaging;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Audit;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using BuildingHub.Integration.Tests.Treasury;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static BuildingHub.Integration.Tests.Ledger.LedgerData;
using Role = BuildingHub.Domain.Access.Role;
using VerificationMethod = BuildingHub.Domain.Identity.VerificationMethod;
using VerifiedPerson = BuildingHub.Domain.Identity.VerifiedPerson;

namespace BuildingHub.Integration.Tests.Messaging;

/// <summary>
/// Approval in the bot instead of a TOTP code (R-0003 FR-11, R-0021 FR-16; step 3.5b), through the real API and webhook
/// against a fake Bale channel: actions and sign-ins approved and rejected, and every way an approval must not count. The
/// manager and an auditor have linked chats. Synthetic people, numbers and messenger IDs only.
/// </summary>
public sealed class ApprovalTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Years = Root + "/fiscal-years";
    private const string Approvals = "buildings/sample-tower/access/approvals";
    private const string SignIn = "access/session/approvals";
    private const long ManagerChat = 7_000_501;
    private const long AuditorChat = 7_000_502;
    private readonly FakeMessenger _bale = new();
    private AppHost _host = null!;
    private ApiClient _manager = null!;
    private string _secret = "";

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(
            database,
            new Dictionary<string, string?> { ["App:PublicBaseUrl"] = "https://hub.example/" },
            services =>
            {
                services.RemoveAll<IMessengerChannel>();
                services.AddSingleton<IMessengerChannel>(_bale);
            });
        _host.Clock.Advance(new DateTimeOffset(Today, new TimeOnly(8, 0), TimeSpan.Zero) - _host.Clock.GetUtcNow());
        var setup = await SetupData.RunAsync(_host);
        await SetupData.StartBooksAsync(_host, First1403);
        await _host.WithDbAsync(async db =>
        {
            var person = VerifiedPerson.Create("+989120000002", "Sample", "Manager", _host.Clock.GetUtcNow(), VerificationMethod.Manual).Value;
            person.AttachAccount(setup.ManagerUserId);
            db.VerifiedPersons.Add(person);
            return await db.SaveChangesAsync();
        });
        _manager = await ManagerAsync(_host);
        await StaffAccounts.CreateAsync(_host, "auditor", Role.Auditor);
        (await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password)).Dispose();

        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        await admin.PostOkAsync<BotSettingsResponse>("platform/bot", new UpdateBotSettingsRequest("123456:sample-token", null));
        await admin.PostOkAsync<BotSettingsResponse>("platform/bot/connect", null);
        await using var scope = _host.Factory.Services.CreateAsyncScope();
        var secret = await scope.ServiceProvider.GetRequiredService<Application.Common.IAppDb>().PlatformSettings.AsNoTracking()
            .Select(s => s.BotWebhookSecretProtected).SingleAsync();
        _secret = scope.ServiceProvider.GetRequiredService<IBotSecrets>().Unprotect(secret)!;

        Assert.False((await _manager.GetSessionAsync()).ApprovalInBot);
        await LinkAsync(ManagerChat, "manager");
        await LinkAsync(AuditorChat, "auditor");
        Assert.True((await _manager.GetSessionAsync()).ApprovalInBot);
    }

    public async ValueTask DisposeAsync()
    {
        _manager.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    [Trait("AC", "R-0021.AC-10")]
    public async Task A_year_is_closed_after_approval_in_the_bot_and_stays_open_after_a_rejection()
    {
        var y1403 = await YearIdAsync(_manager, "1403");
        var asked = await AskAsync(ApprovalAction.CloseFiscalYear, y1403);
        Assert.Equal((ApprovalState.Waiting, (int?)null), (asked.State, asked.Number));
        var message = Assert.Single(_bale.TakeFor(ManagerChat));
        Assert.Contains("1403", message.Text, StringComparison.Ordinal);
        Assert.Contains("Sample Tower", message.Text, StringComparison.Ordinal);
        Assert.Contains("1405/09/30 11:30", message.Text, StringComparison.Ordinal);
        Assert.Equal([$"p:y:{asked.Id}", $"p:n:{asked.Id}"], Buttons(message));
        Assert.False(await _host.WithDbAsync(db => db.OutboundMessages.AnyAsync()));
        await RefusedAsync(CloseAsync(_manager, y1403, asked.Id), "access.approval_invalid");

        await TapAsync(ManagerChat, $"p:y:{asked.Id}", "Approved");
        Assert.Equal(ApprovalState.Approved, (await StateAsync(asked.Id)).State);
        using (var closed = await CloseAsync(_manager, y1403, asked.Id))
        {
            Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        }

        Assert.Equal(ApprovalState.Expired, (await StateAsync(asked.Id)).State);

        // Every step is in the building's audit chain, the answer with the messenger as its channel.
        var events = await _host.WithDbAsync(db => db.AuditEvents.AsNoTracking().Where(e => e.Action.StartsWith("access.approval_")).OrderBy(e => e.Id).ToListAsync());
        Assert.Equal(
            [("access.approval_requested", AuditChannel.Web), ("access.approval_refused", AuditChannel.Web), ("access.approval_approved", AuditChannel.Bale), ("access.approval_used", AuditChannel.Web)],
            events.Select(e => (e.Action, e.Channel)));

        var y1404 = await YearIdAsync(_manager, "1404");
        var rejected = await AskAsync(ApprovalAction.CloseFiscalYear, y1404);
        _bale.TakeFor(ManagerChat);
        await TapAsync(ManagerChat, $"p:n:{rejected.Id}", "Rejected");
        Assert.Equal(ApprovalState.Rejected, (await StateAsync(rejected.Id)).State);
        await RefusedAsync(CloseAsync(_manager, y1404, rejected.Id), "access.approval_invalid");
        Assert.Equal(FiscalYearStatus.Open, (await _manager.GetOkAsync<FiscalYearsResponse>(Years)).Items.Single(y => y.Id == y1404).Status);
        Assert.Equal(1, await FailuresAsync("manager"));
    }

    [Fact]
    [Trait("AC", "R-0021.AC-11")]
    public async Task An_approval_counts_once_for_its_action_in_its_session_only()
    {
        var year = await YearIdAsync(_manager, "1403");
        var account = await TreasuryData.AccountAsync(_host, _manager) with { TotpCode = null };
        var id = (await AskAsync(ApprovalAction.AddBankAccount, null)).Id;
        await TapAsync(ManagerChat, $"p:y:{id}", "Approved", take: true);

        // Not for another action, a sign-in or another session of the same user; none of these uses it up.
        await RefusedAsync(CloseAsync(_manager, year, id), "access.approval_invalid");
        using var other = _host.CreateClient();
        Assert.Equal(LoginOutcome.TotpRequired, await other.LoginAsync("manager", SetupData.ManagerPassword));
        await RefusedAsync(other.PostAsync($"{SignIn}/{id}/complete", null), "access.approval_invalid");
        await other.PostOkAsync<LoginResponse>("access/session/totp", new TotpLoginRequest(StaffAccounts.TotpCode(_host, "manager"), null));
        await other.GetSessionAsync();
        await RefusedAsync(other.PostAsync(TreasuryData.Accounts, account with { ApprovalId = id }), "access.approval_invalid");
        await AssertRefusedAsync(await other.GetAsync($"{Approvals}/{id}"), HttpStatusCode.NotFound, "http.not_found");

        Assert.Single(await _manager.PostOkAsync<IReadOnlyList<BankAccountItem>>(TreasuryData.Accounts, account with { ApprovalId = id }));

        // Nor a second time.
        await RefusedAsync(_manager.PostAsync(TreasuryData.Accounts, account with { ApprovalId = id }), "access.approval_invalid");

        // Nor for another record: approved for one year, sent for the other.
        var close = (await AskAsync(ApprovalAction.CloseFiscalYear, await YearIdAsync(_manager, "1404"))).Id;
        await TapAsync(ManagerChat, $"p:y:{close}", "Approved", take: true);
        await RefusedAsync(CloseAsync(_manager, year, close), "access.approval_invalid");
        await AssertRefusedAsync(await _manager.PostAsync(Approvals, new RequestApprovalRequest(ApprovalAction.CloseFiscalYear, 999_999)), HttpStatusCode.NotFound, "http.not_found");
    }

    [Fact]
    [Trait("AC", "R-0021.AC-11")]
    public async Task Two_simultaneous_uses_of_one_approval_let_one_through()
    {
        var account = await TreasuryData.AccountAsync(_host, _manager) with { TotpCode = null };
        var id = (await AskAsync(ApprovalAction.AddBankAccount, null)).Id;
        await TapAsync(ManagerChat, $"p:y:{id}", "Approved", take: true);

        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => _manager.PostAsync(TreasuryData.Accounts, account with { ApprovalId = id })));

        Assert.Equal(1, answers.Count(a => a.IsSuccessStatusCode));
        Assert.All(answers, a => a.Dispose());
        Assert.Equal(1, await _host.WithDbAsync(db => db.AuditEvents.CountAsync(e => e.Action == "access.approval_used")));
    }

    [Fact]
    [Trait("AC", "R-0021.AC-12")]
    public async Task Without_a_linked_chat_only_the_code_is_offered()
    {
        await StaffAccounts.CreateAsync(_host, "chatless", Role.Auditor);
        using (var enrolled = await StaffAccounts.SignInAsync(_host, "chatless", StaffAccounts.Password))
        {
            Assert.False((await enrolled.GetSessionAsync()).ApprovalInBot);
        }

        using var browser = _host.CreateClient();
        Assert.Equal(new LoginResponse(LoginOutcome.TotpRequired), await PasswordAsync(browser, "chatless", StaffAccounts.Password));
        await RefusedAsync(browser.PostAsync(SignIn, null), "access.approval_unavailable");

        // The chat's link ended, for example because the number moved: it approves nothing more.
        var id = (await AskAsync(ApprovalAction.AddBankAccount, null)).Id;
        await TapAsync(ManagerChat, $"p:y:{id}", "Approved", take: true);
        await _host.WithDbAsync(async db =>
        {
            (await db.MessengerAccounts.SingleAsync(a => a.ProviderUserId == ManagerChat)).End(_host.Clock.GetUtcNow());
            return await db.SaveChangesAsync();
        });
        var account = await TreasuryData.AccountAsync(_host, _manager) with { TotpCode = null, ApprovalId = id };
        await RefusedAsync(_manager.PostAsync(TreasuryData.Accounts, account), "access.approval_invalid");
        await RefusedAsync(_manager.PostAsync(Approvals, new RequestApprovalRequest(ApprovalAction.AddBankAccount)), "access.approval_unavailable");
    }

    [Fact]
    [Trait("AC", "R-0021.AC-13")]
    public async Task An_auditor_signs_in_by_picking_the_number_of_the_page()
    {
        using var browser = _host.CreateClient();
        browser.Http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
        Assert.True((await PasswordAsync(browser, "auditor", StaffAccounts.Password)).ApprovalInBot);
        // Asked late in the five minutes of the second step, which then last as long as the request.
        _host.Clock.Advance(TimeSpan.FromMinutes(4));
        var asked = await browser.PostOkAsync<ApprovalResponse>(SignIn, null);
        var message = Assert.Single(_bale.TakeFor(AuditorChat));
        Assert.Contains(BotText.For(null)["Device.Windows"], message.Text, StringComparison.Ordinal);
        var numbers = Assert.IsType<ChoiceKeyboard>(message.Keyboard).Rows[0].Select(c => c.Text).ToList();
        Assert.Equal(3, numbers.Distinct().Count());
        Assert.Contains(asked.Number!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), numbers);

        // A plain "yes" is no answer to a sign-in, and another person's chat answers nothing.
        await TapAsync(AuditorChat, $"p:y:{asked.Id}", "Closed");
        await TapAsync(ManagerChat, $"p:{asked.Number}:{asked.Id}", "Closed");
        _host.Clock.Advance(TimeSpan.FromMinutes(4));
        Assert.Equal(ApprovalState.Waiting, (await browser.GetOkAsync<ApprovalResponse>($"{SignIn}/{asked.Id}")).State);

        await TapAsync(AuditorChat, $"p:{asked.Number}:{asked.Id}", "Approved");
        Assert.Equal(LoginOutcome.SignedIn, (await browser.PostOkAsync<LoginResponse>($"{SignIn}/{asked.Id}/complete", null)).Outcome);
        Assert.True((await browser.GetSessionAsync()).IsAuthenticated);
        var signIns = await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.TenantId == null && e.Action == "access.login_succeeded").Select(e => e.Changes).ToListAsync());
        Assert.Contains(signIns, changes => changes!.Contains("approval", StringComparison.Ordinal));
        await AssertRefusedAsync(await browser.PostAsync($"{SignIn}/{asked.Id}/complete", null), HttpStatusCode.Unauthorized, "access.totp_login_expired");
    }

    [Theory]
    [Trait("AC", "R-0021.AC-13")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_wrong_number_or_a_rejection_ends_the_sign_in_for_a_code_too(bool wrongNumber)
    {
        using var browser = _host.CreateClient();
        await PasswordAsync(browser, "auditor", StaffAccounts.Password);
        var asked = await browser.PostOkAsync<ApprovalResponse>(SignIn, null);
        var right = $"p:{asked.Number}:{asked.Id}";
        var data = wrongNumber ? Buttons(Assert.Single(_bale.TakeFor(AuditorChat))).First(b => b != right) : $"p:n:{asked.Id}";
        _bale.TakeFor(AuditorChat);

        await TapAsync(AuditorChat, data, wrongNumber ? "WrongNumber" : "Rejected");
        await TapAsync(AuditorChat, right, "Closed");

        Assert.Equal(ApprovalState.Rejected, (await browser.GetOkAsync<ApprovalResponse>($"{SignIn}/{asked.Id}")).State);
        Assert.Equal(1, await FailuresAsync("auditor"));
        var action = wrongNumber ? "access.approval_wrong_number" : "access.approval_rejected";
        Assert.True(await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().AnyAsync(e => e.TenantId == null && e.Action == action && e.Channel == AuditChannel.Bale)));
        await AssertRefusedAsync(
            await browser.PostAsync("access/session/totp", new TotpLoginRequest(StaffAccounts.TotpCode(_host, "auditor"), null)), HttpStatusCode.Unauthorized, "access.totp_login_expired");
        Assert.False((await browser.GetSessionAsync()).IsAuthenticated);

        // A new sign-in is not affected.
        using var again = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);
        Assert.True((await again.GetSessionAsync()).IsAuthenticated);
    }

    [Fact]
    [Trait("AC", "R-0021.AC-14")]
    [Trait("Requirement", "R-0003.FR-11")]
    public async Task The_bot_is_never_both_steps_of_a_sign_in()
    {
        // A sign-in link from the bot.
        await SendAsync(_bale.Callback(ManagerChat, "s"));
        using var linked = _host.CreateClient();
        await linked.GetSessionAsync();
        var byLink = await linked.PostOkAsync<LoginResponse>("access/links/sign-in", new SignInLinkRequest(Token()));
        Assert.Equal(new LoginResponse(LoginOutcome.TotpRequired), byLink);
        await RefusedAsync(linked.PostAsync(SignIn, null), "access.approval_unavailable");

        // A password set through the bot.
        const string password = "through-the-bot-4417";
        await SendAsync(_bale.Callback(ManagerChat, "r"));
        using (var reset = await linked.PostAsync("access/links/reset", new ResetLinkRequest(Token(), password)))
        {
            Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        }

        using var browser = _host.CreateClient();
        Assert.Equal(new LoginResponse(LoginOutcome.TotpRequired), await PasswordAsync(browser, "manager", password));
        await RefusedAsync(browser.PostAsync(SignIn, null), "access.approval_unavailable");

        // Until the app was used once.
        await browser.PostOkAsync<LoginResponse>("access/session/totp", new TotpLoginRequest(StaffAccounts.TotpCode(_host, "manager"), null));
        using var next = _host.CreateClient();
        Assert.True((await PasswordAsync(next, "manager", password)).ApprovalInBot);
        await next.PostOkAsync<ApprovalResponse>(SignIn, null);
    }

    [Fact]
    [Trait("Requirement", "R-0021.FR-16")]
    public async Task Five_rejections_lock_the_account_and_its_approvals()
    {
        for (var i = 0; i < ApprovalRequest.Limit; i++)
        {
            var asked = await AskAsync(ApprovalAction.AddBankAccount, null);
            await TapAsync(ManagerChat, $"p:n:{asked.Id}", "Rejected", take: true);
        }

        await AssertRefusedAsync(await _manager.PostAsync(Approvals, new RequestApprovalRequest(ApprovalAction.AddBankAccount)), HttpStatusCode.Locked, "access.locked_out");
        await AssertRefusedAsync(await _manager.PostAsync(TreasuryData.Accounts, await TreasuryData.AccountAsync(_host, _manager)), HttpStatusCode.Locked, "access.locked_out");
        Assert.True(await _host.WithDbAsync(db => db.AuditEvents.AnyAsync(e => e.Action == "access.locked_out" && e.Channel == AuditChannel.Bale)));

        // An approval given before the lock does not get past it either.
        // Identity ends a lockout by the system's clock, not the test's.
        _host.Clock.Advance(ApprovalRequest.LimitWindow);
        await LockUntilAsync(null);
        var approved = await AskAsync(ApprovalAction.AddBankAccount, null);
        await TapAsync(ManagerChat, $"p:y:{approved.Id}", "Approved", take: true);
        await LockUntilAsync(DateTimeOffset.UtcNow.AddHours(1));
        var account = await TreasuryData.AccountAsync(_host, _manager) with { TotpCode = null, ApprovalId = approved.Id };
        await AssertRefusedAsync(await _manager.PostAsync(TreasuryData.Accounts, account), HttpStatusCode.Locked, "access.locked_out");
    }

    [Fact]
    [Trait("Requirement", "R-0021.FR-16")]
    public async Task Requests_replace_each_other_expire_and_are_limited()
    {
        var first = await AskAsync(ApprovalAction.AddBankAccount, null);
        var second = await AskAsync(ApprovalAction.AddBankAccount, null);
        _bale.TakeFor(ManagerChat);
        await TapAsync(ManagerChat, $"p:y:{first.Id}", "Closed");
        Assert.Equal(ApprovalState.Expired, (await StateAsync(first.Id)).State);

        await TapAsync(ManagerChat, $"p:y:{second.Id}", "Approved");
        await TapAsync(ManagerChat, $"p:n:{second.Id}", "Closed");
        _host.Clock.Advance(ApprovalRequest.Lifetime);
        var account = await TreasuryData.AccountAsync(_host, _manager) with { TotpCode = null, ApprovalId = second.Id };
        await RefusedAsync(_manager.PostAsync(TreasuryData.Accounts, account), "access.approval_invalid");

        var third = await AskAsync(ApprovalAction.AddBankAccount, null);
        _bale.TakeFor(ManagerChat);
        _host.Clock.Advance(ApprovalRequest.Lifetime);
        await TapAsync(ManagerChat, $"p:y:{third.Id}", "Closed");

        // Five in fifteen minutes, whatever became of them.
        await AskAsync(ApprovalAction.AddBankAccount, null);
        await AskAsync(ApprovalAction.AddBankAccount, null);
        await AssertRefusedAsync(await _manager.PostAsync(Approvals, new RequestApprovalRequest(ApprovalAction.AddBankAccount)), HttpStatusCode.TooManyRequests, "access.approval_limit");
        _host.Clock.Advance(ApprovalRequest.LimitWindow);
        await AskAsync(ApprovalAction.AddBankAccount, null);
        Assert.Equal(0, await FailuresAsync("manager"));
    }

    [Fact]
    [Trait("Requirement", "R-0021.FR-16")]
    public async Task A_request_that_does_not_reach_the_chat_is_taken_back_and_never_queued()
    {
        _bale.SendResult = _ => ChannelResult.Failure<bool>("502");
        await AssertRefusedAsync(await _manager.PostAsync(Approvals, new RequestApprovalRequest(ApprovalAction.AddBankAccount)), HttpStatusCode.BadGateway, "access.approval_not_sent");

        Assert.Equal(ApprovalStatus.Revoked, await _host.WithDbAsync(db => db.ApprovalRequests.Select(r => r.Status).SingleAsync()));
        Assert.False(await _host.WithDbAsync(db => db.OutboundMessages.AnyAsync()));
        Assert.True(await AuditedAsync(_host, "access.approval_not_sent"));
    }

    [Fact]
    public async Task Only_the_manager_asks_for_approvals_of_actions()
    {
        using var auditor = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);
        await AssertRefusedAsync(await auditor.PostAsync(Approvals, new RequestApprovalRequest(ApprovalAction.AddBankAccount)), HttpStatusCode.Forbidden, "access.forbidden_role");
        using var visitor = _host.CreateClient();
        await AssertRefusedAsync(await visitor.PostAsync(SignIn, null), HttpStatusCode.Unauthorized, "access.totp_login_expired");
    }

    private Task<ApprovalResponse> AskAsync(ApprovalAction action, long? target) =>
        _manager.PostOkAsync<ApprovalResponse>(Approvals, new RequestApprovalRequest(action, target));

    private Task<ApprovalResponse> StateAsync(long id) => _manager.GetOkAsync<ApprovalResponse>($"{Approvals}/{id}");

    private static Task<HttpResponseMessage> CloseAsync(ApiClient manager, long year, long approvalId) =>
        manager.PostAsync($"{Years}/{year}/close", new CloseFiscalYearRequest(null, approvalId), idempotencyKey: Guid.NewGuid());

    private static async Task RefusedAsync(Task<HttpResponseMessage> answer, string code) => await AssertRefusedAsync(await answer, HttpStatusCode.Conflict, code);

    private Task<int> FailuresAsync(string userName) =>
        _host.WithDbAsync(db => db.Users.Where(u => u.UserName == userName).Select(u => u.AccessFailedCount).SingleAsync());

    private Task<int> LockUntilAsync(DateTimeOffset? end) =>
        _host.WithDbAsync(db => db.Users.Where(u => u.UserName == "manager").ExecuteUpdateAsync(u => u.SetProperty(x => x.LockoutEnd, end)));

    private static async Task<LoginResponse> PasswordAsync(ApiClient browser, string login, string password) =>
        await browser.PostOkAsync<LoginResponse>("access/session/login", new LoginRequest(login, password));

    /// <summary>Presses a button in the chat and checks the bot's reply; <paramref name="take"/> forgets the request's own
    /// message first.</summary>
    private async Task TapAsync(long chat, string data, string reply, bool take = false)
    {
        if (take)
        {
            _bale.TakeFor(chat);
        }

        await SendAsync(_bale.Callback(chat, data));
        Assert.Equal(BotText.For(null)["Approval." + reply], Assert.Single(_bale.TakeFor(chat)).Text);
    }

    private static IEnumerable<string> Buttons(OutgoingMessage message) =>
        Assert.IsType<ChoiceKeyboard>(message.Keyboard).Rows.SelectMany(r => r).Select(c => c.Data!);

    /// <summary>The token of the link the bot just sent the manager.</summary>
    private string Token()
    {
        var url = Assert.IsType<ChoiceKeyboard>(Assert.Single(_bale.TakeFor(ManagerChat)).Keyboard).Rows.Single().Single().Url!;
        return url.Fragment[(url.Fragment.IndexOf("token=", StringComparison.Ordinal) + 6)..];
    }

    /// <summary>Links the chat with the account's own contact and a TOTP code.</summary>
    private async Task LinkAsync(long chat, string userName)
    {
        var phone = await _host.WithDbAsync(db => db.Users.Where(u => u.UserName == userName).Select(u => u.PhoneNumber!).SingleAsync());
        await SendAsync(_bale.Contact(chat, phone.TrimStart('+'), chat));
        await SendAsync(_bale.Text(chat, StaffAccounts.TotpCode(_host, userName)));
        Assert.Contains(_bale.TakeFor(chat), m => m.Text == BotText.For(null)["AccountVerified"]);
    }

    private async Task SendAsync(string update)
    {
        using var client = _host.CreateClient();
        using var content = new StringContent(update, Encoding.UTF8, "application/json");
        using var response = await client.Http.PostAsync("api/buildinghub/v1/messengers/bale/updates/" + _secret, content, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
