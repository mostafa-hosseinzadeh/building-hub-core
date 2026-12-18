using System.Net;
using BuildingHub.Application.Messaging;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Messaging;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Domain.Audit;
using BuildingHub.Domain.Messaging;
using BuildingHub.Infrastructure.Persistence;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using DomainMergeStatus = BuildingHub.Domain.Identity.PersonMergeStatus;
using Role = BuildingHub.Domain.Access.Role;

namespace BuildingHub.Integration.Tests.Messaging;

/// <summary>
/// Step T.3c: a TOTP code in the bot before an account with TOTP is linked (R-0021 FR-5), sign-in links that still ask
/// for it, buildings created by verified users up to their limit (R-0023 FR-2, AC-13), and the merge of two verified
/// persons proved in one bot session and approved by the administrator (ADR 0021 point 9).
/// </summary>
public sealed partial class PlatformBotTests
{
    [Fact]
    [Trait("Requirement", "R-0021.FR-5")]
    public async Task An_account_with_totp_links_the_bot_only_with_a_current_code()
    {
        const long sender = 7_000_401;
        // The manager, verified by hand, uses the bot for the first time.
        await SendAsync(_bale.Contact(sender, "989120000002", sender));
        Assert.Equal(BotText.For(null)["AskTotp"], Assert.Single(_bale.TakeFor(sender)).Text);
        Assert.False(await _host.WithDbAsync(db => db.MessengerAccounts.AnyAsync(a => a.ProviderUserId == sender)));

        var wrong = _bale.Text(sender, "۰۰۰ ۰۰۰");
        await SendAsync(wrong);
        Assert.Equal(BotText.For(null)["TotpWrong"], Assert.Single(_bale.TakeFor(sender)).Text);
        // The code is deleted from the chat, and the wrong one counts and is audited.
        Assert.Contains(_bale.Deleted, d => d.ChatId == sender);
        Assert.True(await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().AnyAsync(e => e.Action == "access.totp_failed" && e.Channel == AuditChannel.Bale)));
        Assert.Equal(1, await _host.WithDbAsync(db => db.Users.Where(u => u.UserName == "manager").Select(u => u.AccessFailedCount).SingleAsync()));

        await SendAsync(_bale.Text(sender, StaffAccounts.TotpCode(_host, "manager")));
        Assert.Contains(_bale.TakeFor(sender), m => m.Keyboard is ChoiceKeyboard);
        var managerId = await _host.WithDbAsync(db => db.Users.Where(u => u.UserName == "manager").Select(u => u.Id).SingleAsync());
        Assert.Equal(managerId, await _host.WithDbAsync(db => db.MessengerAccounts.Where(a => a.ProviderUserId == sender && a.EndedAt == null)
            .Join(db.VerifiedPersons, a => a.PersonId, p => p.Id, (a, p) => p.UserAccountId).SingleAsync()));
        Assert.Equal(0, await _host.WithDbAsync(db => db.Users.Where(u => u.Id == managerId).Select(u => u.AccessFailedCount).SingleAsync()));

        // A sign-in link replaces the password only: the site still asks for the code.
        await SendAsync(_bale.Callback(sender, "s"));
        var token = TokenOf(Assert.Single(_bale.TakeFor(sender)));
        using var browser = _host.CreateClient();
        await browser.GetSessionAsync();
        Assert.Equal(LoginOutcome.TotpRequired, (await browser.PostOkAsync<LoginResponse>("access/links/sign-in", new SignInLinkRequest(token))).Outcome);
        Assert.False((await browser.GetSessionAsync()).IsAuthenticated);
        var login = await browser.PostOkAsync<LoginResponse>("access/session/totp", new TotpLoginRequest(StaffAccounts.TotpCode(_host, "manager"), null));
        Assert.Equal(LoginOutcome.SignedIn, login.Outcome);
        Assert.Equal(managerId, (await browser.GetSessionAsync()).UserId);
    }

    [Fact]
    [Trait("Requirement", "R-0021.FR-5")]
    public async Task An_account_that_must_have_totp_and_has_none_is_sent_to_the_site_first()
    {
        // An auditor of the building, verified by hand, who never signed in to enrol TOTP.
        await StaffAccounts.CreateAsync(_host, "bot-auditor", Role.Auditor);
        var phone = await _host.WithDbAsync(db => db.Users.Where(u => u.UserName == "bot-auditor").Select(u => u.PhoneNumber!).SingleAsync());
        const long sender = 7_000_402;

        await SendAsync(_bale.Contact(sender, phone.TrimStart('+'), sender));

        Assert.Equal(BotText.For(null)["EnrolTotpFirst"], Assert.Single(_bale.TakeFor(sender)).Text);
        Assert.False(await _host.WithDbAsync(db => db.MessengerAccounts.AnyAsync(a => a.ProviderUserId == sender)));
    }

    [Fact]
    [Trait("AC", "R-0023.AC-13")]
    public async Task Only_a_verified_user_creates_a_building_and_only_up_to_the_limit()
    {
        // An account that never verified its mobile is refused (AC-13); so is the administrator (FR-2).
        await StaffAccounts.CreateAsync(_host, "unverified-founder", null);
        using (var unverified = await StaffAccounts.SignInAsync(_host, "unverified-founder", StaffAccounts.Password))
        {
            Assert.False((await unverified.GetOkAsync<BuildingAllowanceResponse>("access/buildings/allowance")).Verified);
            await ApiClient.AssertProblemAsync(await unverified.PostAsync("access/buildings", Setup("unverified-tower")), HttpStatusCode.Conflict, "tenancy.verification_required");
        }

        await ApiClient.AssertProblemAsync(await _admin.PostAsync("access/buildings", Setup("admin-tower")), HttpStatusCode.Forbidden, "tenancy.administrator_creates_none");

        const long sender = 7_000_403;
        var userId = await VerifyAsync(sender, "989120000403", "Sample", "Founder");
        using var founder = await SignInWithBotAsync(sender);
        Assert.Equal(new BuildingAllowanceResponse(true, 0, 3), await founder.GetOkAsync<BuildingAllowanceResponse>("access/buildings/allowance"));

        var created = await founder.PostOkAsync<NewBuildingResponse>("access/buildings", Setup("founder-tower"));
        // The creator is the manager: a privileged role, so TOTP enrolment comes first.
        var session = await founder.GetSessionAsync();
        Assert.True(session.TotpEnrolmentRequired);
        Assert.Contains(session.Buildings, b => b.Id == created.Id && b.Route == "founder-tower");
        await StaffAccounts.EnrolTotpAsync(founder);
        Assert.Contains(Contracts.Access.Role.Manager, (await founder.GetOkAsync<BuildingSessionResponse>("buildings/founder-tower/access/session")).Roles);

        // The administrator gives this user a limit of their own.
        var limited = await _admin.PostOkAsync<UserSummary>($"access/users/{userId}/building-limit", new BuildingLimitRequest(1));
        Assert.Equal(1, limited.MaxBuildings);
        await ApiClient.AssertProblemAsync(await _admin.PostAsync($"access/users/{userId}/building-limit", new BuildingLimitRequest(-1)), HttpStatusCode.BadRequest, "validation.invalid_request");
        Assert.Equal(new BuildingAllowanceResponse(true, 1, 1), await founder.GetOkAsync<BuildingAllowanceResponse>("access/buildings/allowance"));
        await ApiClient.AssertProblemAsync(await founder.PostAsync("access/buildings", Setup("second-tower")), HttpStatusCode.Conflict, "tenancy.building_limit");

        // Back to the platform's limit, which the administrator sets.
        await _admin.PostOkAsync<UserSummary>($"access/users/{userId}/building-limit", new BuildingLimitRequest(null));
        var settings = await _admin.GetOkAsync<PlatformSettingsResponse>("platform/settings");
        Assert.Equal(3, settings.MaxBuildingsPerUser);
        var changed = await _admin.PostOkAsync<PlatformSettingsResponse>(
            "platform/settings", new UpdatePlatformSettingsRequest(settings.LookupLimitPerDay, settings.BotMessenger, settings.BotUserName, 2));
        Assert.Equal(2, changed.MaxBuildingsPerUser);
        await founder.PostOkAsync<NewBuildingResponse>("access/buildings", Setup("second-tower"));
        await ApiClient.AssertProblemAsync(await founder.PostAsync("access/buildings", Setup("third-tower")), HttpStatusCode.Conflict, "tenancy.building_limit");
        Assert.True(await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().AnyAsync(e => e.Action == "access.building_limit_set")));
    }

    [Fact]
    [Trait("Requirement", "ADR-0021.9")]
    public async Task A_merge_proved_in_one_session_keeps_the_old_account_with_the_new_number()
    {
        // The old holder: an account with a user name and password, a resident of the building, linked to the bot.
        var oldUserId = await MemberAccountAsync("mover");
        var phone = await _host.WithDbAsync(db => db.Users.Where(u => u.Id == oldUserId).Select(u => u.PhoneNumber!).SingleAsync());
        var shared = phone.TrimStart('+');
        const long oldSender = 7_000_404;
        const long newSender = 7_000_405;
        await SendAsync(_bale.Contact(oldSender, shared, oldSender));
        _bale.TakeFor(oldSender);
        var oldPerson = await _host.WithDbAsync(db => db.VerifiedPersons.Where(p => p.UserAccountId == oldUserId).Select(p => p.Id).SingleAsync());

        // The number moves to a new messenger account, verified as someone new, who accepts another record of the building.
        var newUserId = await VerifyAsync(newSender, shared, "Sample", "Mover");
        Assert.NotEqual(oldUserId, newUserId);
        var tower = await _host.WithDbAsync(db => db.Tenants.Where(t => t.Route == "sample-tower").Select(t => t.Id).SingleAsync());
        Assert.True(await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().AnyAsync(e => e.Action == "identity.number_moved" && e.TenantId == tower)));
        var secondRecord = await ResidentAsync("Sample Mover", phone);
        await SendAsync(_bale.Callback(newSender, $"a:{secondRecord}"));
        _bale.TakeFor(newSender);

        // The old account, signed in on the site, opens the bot in the new person's chat and confirms.
        using var old = await StaffAccounts.SignInAsync(_host, "mover", StaffAccounts.Password);
        await ApiClient.AssertProblemAsync(await _admin.PostAsync("access/account/merge-link", null), HttpStatusCode.Conflict, "identity.nothing_to_merge");
        var link = await old.PostOkAsync<ConnectLinkResponse>("access/account/merge-link", null);
        Assert.StartsWith("https://ble.ir/sample_hub_bot?start=g_", link.Link, StringComparison.Ordinal);
        await SendAsync(_bale.Text(newSender, "/start " + link.Link[(link.Link.IndexOf("?start=", StringComparison.Ordinal) + 7)..]));
        var asked = Assert.Single(_bale.TakeFor(newSender));
        Assert.Equal(["g:y", "g:n"], Assert.IsType<ChoiceKeyboard>(asked.Keyboard).Rows.Single().Select(c => c.Data));
        await SendAsync(_bale.Callback(newSender, "g:y"));
        Assert.Equal(BotText.For(null)["MergeRequested"], Assert.Single(_bale.TakeFor(newSender)).Text);

        var pending = Assert.Single(await _admin.GetOkAsync<IReadOnlyList<PersonMergeItem>>("access/person-merges?status=Pending"));
        Assert.Equal((oldPerson, oldUserId, newUserId, phone), (pending.Kept.PersonId, pending.Kept.UserId, pending.Merged.UserId, pending.Merged.Mobile));
        await ApiClient.AssertProblemAsync(await _manager.PostAsync($"access/person-merges/{pending.Id}/approve", null), HttpStatusCode.Forbidden, "access.forbidden_role");
        using (var approved = await _admin.PostAsync($"access/person-merges/{pending.Id}/approve", null))
        {
            Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        }

        await ApiClient.AssertProblemAsync(await _admin.PostAsync($"access/person-merges/{pending.Id}/refuse", null), HttpStatusCode.Conflict, "identity.merge_not_open");

        // The old person and account survive with the new number; the new ones are kept, closed.
        var persons = await _host.WithDbAsync(db => db.VerifiedPersons.AsNoTracking().Where(p => p.UserAccountId == oldUserId || p.UserAccountId == newUserId).ToListAsync());
        var kept = Assert.Single(persons, p => p.UserAccountId == oldUserId);
        var merged = Assert.Single(persons, p => p.UserAccountId == newUserId);
        Assert.Equal((phone, (long?)null), (kept.Mobile, kept.MergedIntoId));
        Assert.Equal((null, (long?)kept.Id), (merged.Mobile, merged.MergedIntoId));
        var accounts = await _host.WithDbAsync(db => db.Users.AsNoTracking().Where(u => u.Id == oldUserId || u.Id == newUserId).ToListAsync());
        Assert.True(accounts.Single(u => u.Id == oldUserId).PhoneNumberConfirmed);
        var closed = accounts.Single(u => u.Id == newUserId);
        Assert.Equal((oldUserId, false, (string?)null), (closed.MergedIntoId, closed.PhoneNumberConfirmed, closed.PasswordHash));

        // The chat acts for the old account; the duplicate record is unlinked and the second membership gone.
        Assert.Equal(kept.Id, await _host.WithDbAsync(db => db.MessengerAccounts.Where(a => a.ProviderUserId == newSender && a.EndedAt == null).Select(a => a.PersonId).SingleAsync()));
        Assert.Null(await _host.WithDbAsync(db => db.Parties.IgnoreQueryFilters().Where(p => p.Id == secondRecord).Select(p => p.PersonId).SingleAsync()));
        Assert.Equal([oldUserId], await _host.WithDbAsync(db => db.Memberships.IgnoreQueryFilters().Where(m => m.TenantId == tower && (m.UserId == oldUserId || m.UserId == newUserId)).Select(m => m.UserId).ToListAsync()));
        var events = await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().AsNoTracking().Where(e => e.Action == "identity.persons_merged").ToListAsync());
        Assert.Contains(events, e => e.TenantId == null);
        Assert.Contains(events, e => e.TenantId == tower && e.Changes!.Contains("\"recordsUnlinked\":1", StringComparison.Ordinal));
        var notice = await _host.WithDbAsync(db => db.OutboundMessages.AsNoTracking().Where(m => m.ChatId == newSender).OrderByDescending(m => m.Id).FirstAsync());
        Assert.Equal(OutboundStatus.Pending, notice.Status);

        // The old account signs in as before, verified again, still an active member of its building.
        using var again = await StaffAccounts.SignInAsync(_host, "mover", StaffAccounts.Password);
        Assert.False((await again.GetSessionAsync()).VerificationRequired);
        Assert.True(await _host.WithDbAsync(db => db.Memberships.IgnoreQueryFilters().AnyAsync(m => m.TenantId == tower && m.UserId == oldUserId && m.Status == Domain.Tenancy.MembershipStatus.Active)));

        await SendAsync(_bale.Callback(newSender, "r"));
        var reset = TokenOf(Assert.Single(_bale.TakeFor(newSender)));
        Assert.Equal(oldUserId, await _host.WithDbAsync(db => db.OneTimeLinks.Where(l => l.TokenHash == Domain.Access.OneTimeLink.HashOf(reset)).Select(l => l.UserId).SingleAsync()));
    }

    [Fact]
    [Trait("Requirement", "ADR-0021.9")]
    public async Task A_refused_merge_changes_nothing_and_the_person_is_told()
    {
        var oldUserId = await MemberAccountAsync("refused-mover");
        var shared = (await _host.WithDbAsync(db => db.Users.Where(u => u.Id == oldUserId).Select(u => u.PhoneNumber!).SingleAsync())).TrimStart('+');
        const long newSender = 7_000_406;
        await SendAsync(_bale.Contact(7_000_407, shared, 7_000_407));
        var newUserId = await VerifyAsync(newSender, shared, "Sample", "Refused");
        using var old = await StaffAccounts.SignInAsync(_host, "refused-mover", StaffAccounts.Password);
        var link = await old.PostOkAsync<ConnectLinkResponse>("access/account/merge-link", null);
        var start = "/start " + link.Link[(link.Link.IndexOf("?start=", StringComparison.Ordinal) + 7)..];

        // "No" changes nothing; the link is used up.
        await SendAsync(_bale.Text(newSender, start));
        _bale.TakeFor(newSender);
        await SendAsync(_bale.Callback(newSender, "g:n"));
        Assert.Equal(BotText.For(null)["MergeCancelled"], Assert.Single(_bale.TakeFor(newSender)).Text);
        await SendAsync(_bale.Text(newSender, start));
        Assert.Equal(BotText.For(null)["MergeInvalid"], Assert.Single(_bale.TakeFor(newSender)).Text);

        link = await old.PostOkAsync<ConnectLinkResponse>("access/account/merge-link", null);
        await SendAsync(_bale.Text(newSender, "/start " + link.Link[(link.Link.IndexOf("?start=", StringComparison.Ordinal) + 7)..]));
        await SendAsync(_bale.Callback(newSender, "g:y"));
        _bale.TakeFor(newSender);
        var merge = await _host.WithDbAsync(db => db.PersonMerges.AsNoTracking().SingleAsync(m => m.RequestedByUserId == oldUserId));
        using (var refused = await _admin.PostAsync($"access/person-merges/{merge.Id}/refuse", null))
        {
            Assert.Equal(HttpStatusCode.NoContent, refused.StatusCode);
        }

        Assert.Equal(DomainMergeStatus.Refused, await _host.WithDbAsync(db => db.PersonMerges.Where(m => m.Id == merge.Id).Select(m => m.Status).SingleAsync()));
        Assert.Equal(shared, (await _host.WithDbAsync(db => db.VerifiedPersons.Where(p => p.UserAccountId == newUserId).Select(p => p.Mobile).SingleAsync()))!.TrimStart('+'));
        Assert.Null(await _host.WithDbAsync(db => db.Users.Where(u => u.Id == newUserId).Select(u => u.MergedIntoId).SingleAsync()));
        Assert.True(await _host.WithDbAsync(db => db.OutboundMessages.AnyAsync(m => m.ChatId == newSender && m.Status == OutboundStatus.Pending)));
    }

    /// <summary>An account with a user name and password whose verified person is linked to a record of the sample
    /// building and is an active member there.</summary>
    private async Task<long> MemberAccountAsync(string userName)
    {
        var id = await StaffAccounts.CreateAsync(_host, userName, null);
        await using var scope = _host.Factory.Services.CreateAsyncScope();
        await AppHost.EnterSampleBuildingAsync(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<BuildingHubDbContext>();
        var phone = await db.Users.Where(u => u.Id == id).Select(u => u.PhoneNumber!).SingleAsync();
        await StaffAccounts.MemberAsync(db, id, phone, "Sample", userName, _host.Clock.GetUtcNow());
        return id;
    }

    private static BuildingSetup Setup(string route) =>
        new(route, "Sample " + route, null, null, new DateOnly(2026, 3, 21), CurrencyUnit.Irt, DigitStyle.Persian);
}
