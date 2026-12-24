using System.Net;
using System.Text;
using BuildingHub.Application.Messaging;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Messaging;
using BuildingHub.Contracts.People;
using BuildingHub.Domain.Audit;
using BuildingHub.Domain.Messaging;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using BuildingHub.Integration.Tests.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OneTimeLink = BuildingHub.Domain.Access.OneTimeLink;
using VerificationMethod = BuildingHub.Domain.Identity.VerificationMethod;
using VerifiedPerson = BuildingHub.Domain.Identity.VerifiedPerson;

namespace BuildingHub.Integration.Tests.Messaging;

/// <summary>
/// The verification part of the platform bot (R-0021 FR-15; ADR 0021 points 2, 7 and 8; step T.3b), through the real
/// webhook against a fake Bale channel: contact-share verification, refusal of a contact that is not the sender's
/// (R-0021 AC-2, R-0023 AC-10), the number move (R-0023 AC-11, faults 5 and 6), invitations in the bot, one-time
/// sign-in and reset links, unverified accounts sent to verify, de-duplication, private chats only, the webhook's
/// secret and the outbox. Synthetic people, numbers and messenger IDs only.
/// </summary>
public sealed partial class PlatformBotTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string PublicBaseUrl = "https://hub.example/";
    private static readonly DateOnly From = new(2026, 3, 21);
    private static int _apartments = 300;
    private readonly FakeMessenger _bale = new();
    private AppHost _host = null!;
    private ApiClient _manager = null!;
    private ApiClient _admin = null!;
    private string _secret = "";

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(
            database,
            new Dictionary<string, string?> { ["App:PublicBaseUrl"] = PublicBaseUrl },
            services =>
            {
                services.RemoveAll<IMessengerChannel>();
                services.AddSingleton<IMessengerChannel>(_bale);
            });
        var setup = await SetupData.RunAsync(_host);

        // The manager verified earlier, so they keep entering the building once the bot is set up.
        await _host.WithDbAsync(async db =>
        {
            var person = VerifiedPerson.Create("+989120000002", "Sample", "Manager", _host.Clock.GetUtcNow(), VerificationMethod.Manual).Value;
            person.AttachAccount(setup.ManagerUserId);
            db.VerifiedPersons.Add(person);
            return await db.SaveChangesAsync();
        });
        _manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
        _admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);

        var settings = await _admin.PostOkAsync<BotSettingsResponse>("platform/bot", new UpdateBotSettingsRequest("123456:sample-token", null));
        Assert.True(settings.TokenSet);
        var connected = await _admin.PostOkAsync<BotSettingsResponse>("platform/bot/connect", null);
        Assert.Equal("sample_hub_bot", connected.UserName);
        await using var scope = _host.Factory.Services.CreateAsyncScope();
        var protectedSecret = await scope.ServiceProvider.GetRequiredService<Application.Common.IAppDb>().PlatformSettings.AsNoTracking()
            .Select(s => s.BotWebhookSecretProtected).SingleAsync();
        _secret = scope.ServiceProvider.GetRequiredService<IBotSecrets>().Unprotect(protectedSecret)!;
    }

    public async ValueTask DisposeAsync()
    {
        _manager.Dispose();
        _admin.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    [Trait("Requirement", "R-0021.FR-15")]
    public async Task Sharing_ones_own_contact_verifies_the_mobile_and_gives_an_account()
    {
        await ResidentAsync("Sample Shareholder", "+989120000301");
        const long sender = 7_000_301;

        await SendAsync(_bale.Text(sender, "/start sample-tower"));
        var welcome = Assert.Single(_bale.TakeFor(sender));
        Assert.IsType<ContactRequestKeyboard>(welcome.Keyboard);

        await SendAsync(_bale.Contact(sender, "989120000301", sender));
        // The building's record suggests the name, as the sender proved holding the number.
        Assert.Equal(["Sample"], Assert.IsType<SuggestionKeyboard>(Assert.Single(_bale.TakeFor(sender)).Keyboard).Suggestions);
        await SendAsync(_bale.Text(sender, "Sample"));
        Assert.Equal(["Shareholder"], Assert.IsType<SuggestionKeyboard>(Assert.Single(_bale.TakeFor(sender)).Keyboard).Suggestions);
        await SendAsync(_bale.Text(sender, "Shareholder"));

        var sent = _bale.TakeFor(sender);
        Assert.Contains(sent, m => m.Keyboard is ChoiceKeyboard);
        var person = await _host.WithDbAsync(db => db.VerifiedPersons.AsNoTracking().SingleAsync(p => p.Mobile == "+989120000301"));
        Assert.Equal(("Sample", "Shareholder", VerificationMethod.Messenger), (person.FirstName, person.LastName, person.Method));
        Assert.NotNull(person.UserAccountId);
        var link = await _host.WithDbAsync(db => db.MessengerAccounts.AsNoTracking().SingleAsync(a => a.PersonId == person.Id));
        Assert.Equal((sender, sender, true), (link.ProviderUserId, link.ChatId, link.IsOpen));
        var verified = await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(e => e.Action == "identity.verified" && e.EntityId == person.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal((AuditChannel.Bale, person.UserAccountId), (verified.Channel, verified.UserId));
        Assert.DoesNotContain("9120000301", verified.Changes, StringComparison.Ordinal);

        // A repeated share from the same messenger account changes nothing.
        await SendAsync(_bale.Contact(sender, "989120000301", sender));
        Assert.Equal(1, await _host.WithDbAsync(db => db.VerifiedPersons.CountAsync(p => p.Mobile == "+989120000301")));
    }

    [Theory]
    [Trait("AC", "R-0021.AC-2")]
    [Trait("AC", "R-0023.AC-10")]
    [InlineData("someone else's card", 7_100_999L, false)]
    [InlineData("a card without a user", null, false)]
    [InlineData("a forwarded own card", 7_000_302L, true)]
    public async Task A_contact_that_is_not_the_senders_own_is_refused(string because, long? cardUserId, bool forwarded)
    {
        const long sender = 7_000_302;
        await SendAsync(_bale.Contact(sender, "989120000302", cardUserId, forwarded));

        var answer = Assert.Single(_bale.TakeFor(sender));
        Assert.IsType<ContactRequestKeyboard>(answer.Keyboard);
        Assert.False(await _host.WithDbAsync(db => db.VerifiedPersons.AnyAsync(p => p.Mobile == "+989120000302")), because);
        Assert.False(await _host.WithDbAsync(db => db.Conversations.AnyAsync(c => c.ChatId == sender && c.ProvedMobile != null)), because);
        Assert.True(await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().AnyAsync(e => e.Action == "messaging.contact_refused" && e.Channel == AuditChannel.Bale)));
    }

    [Fact]
    [Trait("AC", "R-0023.AC-11")]
    [Trait("Fault", "ADR-0021.5")]
    [Trait("Fault", "ADR-0021.6")]
    public async Task A_number_shared_by_another_messenger_account_moves_to_it()
    {
        const long oldSender = 7_000_303;
        const long newSender = 7_000_304;
        var party = await ResidentAsync("Sample Mover", "+989120000303");
        var oldUserId = await VerifyAsync(oldSender, "989120000303", "Sample", "Mover");
        await SendAsync(_bale.Callback(oldSender, $"a:{party}"));
        Assert.Contains(_bale.TakeFor(oldSender), m => m.Text.Contains("Sample Tower", StringComparison.Ordinal));
        using var oldSession = await SignInWithBotAsync(oldSender);
        Assert.Contains(Role.Resident, (await oldSession.GetOkAsync<BuildingSessionResponse>("buildings/sample-tower/access/session")).Roles);
        await SendAsync(_bale.Callback(oldSender, "r"));
        var pendingReset = TokenOf(Assert.Single(_bale.TakeFor(oldSender)));

        var newUserId = await VerifyAsync(newSender, "989120000303", "Sample", "Newholder");

        var people = await _host.WithDbAsync(db => db.VerifiedPersons.AsNoTracking().Where(p => p.UserAccountId == oldUserId || p.UserAccountId == newUserId).ToListAsync());
        var old = Assert.Single(people, p => p.UserAccountId == oldUserId);
        Assert.Null(old.Mobile);
        Assert.NotNull(old.MobileReleasedAt);
        Assert.Equal("+989120000303", Assert.Single(people, p => p.UserAccountId == newUserId).Mobile);
        Assert.NotEqual(oldUserId, newUserId);
        // The old holder keeps their link and membership, but their sessions, bot link and open links end.
        Assert.Equal(old.Id, await _host.WithDbAsync(db => db.Parties.Where(p => p.Id == party).Select(p => p.PersonId).SingleAsync()));
        // At once the old holder enters no building, and their session ends at its next check (within a minute).
        await ApiClient.AssertProblemAsync(await oldSession.GetAsync("buildings/sample-tower/access/session"), HttpStatusCode.Conflict, "tenancy.verification_required");
        _host.Clock.Advance(TimeSpan.FromMinutes(2));
        await ApiClient.AssertProblemAsync(await oldSession.GetAsync("buildings/sample-tower/access/session"), HttpStatusCode.Unauthorized, "access.unauthenticated");
        Assert.False(await _host.WithDbAsync(db => db.MessengerAccounts.AnyAsync(a => a.ProviderUserId == oldSender && a.EndedAt == null)));
        using (var reset = await _host.CreateClient().PostAsync("access/links/reset", new ResetLinkRequest(pendingReset, "moved-pass-2291-q")))
        {
            await ApiClient.AssertProblemAsync(reset, HttpStatusCode.BadRequest, "access.link_invalid");
        }

        // The old chat is told through the outbox.
        var notice = await _host.WithDbAsync(db => db.OutboundMessages.AsNoTracking().SingleAsync(m => m.ChatId == oldSender));
        Assert.Equal(OutboundStatus.Pending, notice.Status);
        await using (var scope = _host.Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<Outbox>().SendDueAsync(TestContext.Current.CancellationToken);
        }

        Assert.Single(_bale.TakeFor(oldSender));
        var sentNotice = await _host.WithDbAsync(db => db.OutboundMessages.AsNoTracking().SingleAsync(m => m.ChatId == oldSender));
        Assert.Equal((OutboundStatus.Sent, null), (sentNotice.Status, sentNotice.Text));

        // The new holder sees no invitation the old holder accepted, and the old account's messenger user is not theirs.
        await SendAsync(_bale.Callback(newSender, "i"));
        Assert.Contains(_bale.TakeFor(newSender), m => m.Keyboard is null && m.Text.Length > 0);
        Assert.True(await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().AnyAsync(e => e.Action == "identity.number_moved" && e.Channel == AuditChannel.Bale)));
    }

    [Fact]
    [Trait("Requirement", "R-0021.FR-15")]
    public async Task Invitations_are_listed_accepted_and_declined_in_the_bot()
    {
        const long sender = 7_000_305;
        var accepted = await ResidentAsync("Sample Joiner", "+989120000305");
        await VerifyAsync(sender, "989120000305", "Sample", "Joiner");

        await SendAsync(_bale.Callback(sender, "i"));
        var listed = Assert.Single(_bale.TakeFor(sender));
        var buttons = Assert.IsType<ChoiceKeyboard>(listed.Keyboard).Rows.Single();
        Assert.Equal([$"a:{accepted}", $"d:{accepted}"], buttons.Select(b => b.Data));

        await SendAsync(_bale.Callback(sender, $"a:{accepted}"));
        Assert.Single(_bale.TakeFor(sender));
        var joined = await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().AsNoTracking().SingleAsync(e => e.Action == "tenancy.invitation_accepted" && e.EntityId == accepted.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(AuditChannel.Bale, joined.Channel);
        Assert.NotNull(await _host.WithDbAsync(db => db.Parties.Where(p => p.Id == accepted).Select(p => p.PersonId).SingleAsync()));

        // An answered invitation cannot be answered again.
        await SendAsync(_bale.Callback(sender, $"d:{accepted}"));
        Assert.Single(_bale.TakeFor(sender));
        Assert.False(await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().AnyAsync(e => e.Action == "tenancy.invitation_declined" && e.EntityId == accepted.ToString(System.Globalization.CultureInfo.InvariantCulture))));
    }

    [Fact]
    [Trait("Requirement", "R-0021.FR-15")]
    public async Task A_sign_in_link_works_once_and_for_15_minutes()
    {
        const long sender = 7_000_306;
        await VerifyAsync(sender, "989120000306", "Sample", "Linker");

        await SendAsync(_bale.Callback(sender, "s"));
        var message = Assert.Single(_bale.TakeFor(sender));
        var url = Assert.Single(Assert.IsType<ChoiceKeyboard>(message.Keyboard).Rows.Single()).Url!;
        Assert.StartsWith(PublicBaseUrl + "link/sign-in#token=", url.AbsoluteUri, StringComparison.Ordinal);
        var token = TokenOf(message);

        using var browser = _host.CreateClient();
        await browser.GetSessionAsync();
        var login = await browser.PostOkAsync<LoginResponse>("access/links/sign-in", new SignInLinkRequest(token));
        Assert.Equal(LoginOutcome.SignedIn, login.Outcome);
        Assert.True((await browser.GetSessionAsync()).IsAuthenticated);

        using var again = _host.CreateClient();
        await again.GetSessionAsync();
        await ApiClient.AssertProblemAsync(await again.PostAsync("access/links/sign-in", new SignInLinkRequest(token)), HttpStatusCode.BadRequest, "access.link_invalid");

        await SendAsync(_bale.Callback(sender, "s"));
        var late = TokenOf(Assert.Single(_bale.TakeFor(sender)));
        _host.Clock.Advance(OneTimeLink.Lifetime);
        await ApiClient.AssertProblemAsync(await again.PostAsync("access/links/sign-in", new SignInLinkRequest(late)), HttpStatusCode.BadRequest, "access.link_invalid");
        // The token is stored only as its hash.
        Assert.False(await _host.WithDbAsync(db => db.OneTimeLinks.AnyAsync(l => l.TokenHash == late)));
    }

    [Fact]
    public async Task A_reset_link_sets_a_new_password()
    {
        const long sender = 7_000_307;
        var userId = await VerifyAsync(sender, "989120000307", "Sample", "Resetter");
        await SendAsync(_bale.Callback(sender, "r"));
        var token = TokenOf(Assert.Single(_bale.TakeFor(sender)));

        using var browser = _host.CreateClient();
        await browser.GetSessionAsync();
        await ApiClient.AssertProblemAsync(await browser.PostAsync("access/links/reset", new ResetLinkRequest(token, "short")), HttpStatusCode.BadRequest, "validation.invalid_request");
        using (var reset = await browser.PostAsync("access/links/reset", new ResetLinkRequest(token, "resetter-pass-8812-w")))
        {
            Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        }

        using var signedIn = _host.CreateClient();
        await signedIn.GetSessionAsync();
        Assert.Equal(LoginOutcome.SignedIn, await signedIn.LoginAsync("09120000307", "resetter-pass-8812-w"));
        Assert.Equal(userId, (await signedIn.GetSessionAsync()).UserId);
    }

    /// <summary>The first administrator's account has an unverified mobile (ADR 0021 point 1); the administrator
    /// is the one account without a role that still enters every building, read-only (R-0023 FR-5).</summary>
    [Fact]
    public async Task An_unverified_account_verifies_through_a_connect_link_before_it_enters_a_building()
    {
        var session = await _admin.GetSessionAsync();
        Assert.True(session.VerificationRequired);
        Assert.Equal("https://ble.ir/sample_hub_bot", session.BotLink);
        await ApiClient.AssertProblemAsync(await _admin.GetAsync("buildings/sample-tower/access/session"), HttpStatusCode.Conflict, "tenancy.verification_required");
        Assert.False((await _manager.GetSessionAsync()).VerificationRequired);

        var connect = await _admin.PostOkAsync<ConnectLinkResponse>("access/account/connect-link", null);
        Assert.StartsWith("https://ble.ir/sample_hub_bot?start=c_", connect.Link, StringComparison.Ordinal);
        var start = connect.Link[(connect.Link.IndexOf("?start=", StringComparison.Ordinal) + 7)..];
        const long sender = 7_000_308;
        await SendAsync(_bale.Text(sender, "/start " + start));
        Assert.Contains("Sample Admin", Assert.Single(_bale.TakeFor(sender)).Text, StringComparison.Ordinal);
        // A number other than the account's is refused for an account that never verified.
        await SendAsync(_bale.Contact(sender, "989120000399", sender));
        Assert.Single(_bale.TakeFor(sender));
        Assert.False(await _host.WithDbAsync(db => db.VerifiedPersons.AnyAsync(p => p.Mobile == "+989120000399")));

        // The administrator's account has TOTP: the chat is linked only after a current code (R-0021 FR-5).
        await SendAsync(_bale.Contact(sender, "989120000001", sender));
        Assert.Equal(BotText.For(null)["AskTotp"], Assert.Single(_bale.TakeFor(sender)).Text);
        await SendAsync(_bale.Text(sender, StaffAccounts.TotpCode(_host, "admin")));
        Assert.Single(_bale.TakeFor(sender));
        await SendAsync(_bale.Text(sender, "Sample"));
        await SendAsync(_bale.Text(sender, "Admin"));

        var adminId = await _host.WithDbAsync(db => db.Users.Where(u => u.UserName == "admin").Select(u => u.Id).SingleAsync());
        Assert.Equal(adminId, await _host.WithDbAsync(db => db.VerifiedPersons.Where(p => p.Mobile == "+989120000001").Select(p => p.UserAccountId).SingleAsync()));
        // The verification renewed the account's stamp, so the administrator signs in again.
        using var again = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        Assert.False((await again.GetSessionAsync()).VerificationRequired);
        using var entered = await again.GetAsync("buildings/sample-tower/access/session");
        Assert.Equal(HttpStatusCode.OK, entered.StatusCode);
        // A used connect link does not open the bot again.
        await SendAsync(_bale.Text(7_000_398, "/start " + start));
        Assert.Single(_bale.TakeFor(7_000_398));
        Assert.False(await _host.WithDbAsync(db => db.Conversations.AnyAsync(c => c.ChatId == 7_000_398 && c.ConnectUserId != null)));
    }

    [Fact]
    public async Task An_update_is_handled_once_and_group_messages_are_ignored()
    {
        const long sender = 7_000_309;
        var update = _bale.Text(sender, "/start", updateId: 900_309);
        await SendAsync(update);
        await SendAsync(update);
        Assert.Single(_bale.TakeFor(sender));

        await SendAsync(_bale.Text(sender, "/start", chatType: "group"));
        Assert.Empty(_bale.TakeFor(-1000 - sender));
        Assert.Empty(_bale.TakeFor(sender));
    }

    [Fact]
    [Trait("Requirement", "R-0021.NFR-1")]
    public async Task The_webhook_answers_only_with_its_secret()
    {
        using var client = _host.CreateClient();
        using var wrong = await client.Http.PostAsync("api/buildinghub/v1/messengers/bale/updates/" + new string('0', 64), Json(_bale.Text(7_000_310, "/start")), TestContext.Current.CancellationToken);
        await ApiClient.AssertProblemAsync(wrong, HttpStatusCode.NotFound, "messaging.unknown_webhook");
        using var otherMessenger = await client.Http.PostAsync("api/buildinghub/v1/messengers/telegram/updates/" + _secret, Json(_bale.Text(7_000_310, "/start")), TestContext.Current.CancellationToken);
        await ApiClient.AssertProblemAsync(otherMessenger, HttpStatusCode.NotFound, "messaging.unknown_webhook");
        Assert.Empty(_bale.TakeFor(7_000_310));

        using var garbage = await client.Http.PostAsync("api/buildinghub/v1/messengers/bale/updates/" + _secret, Json("{not json"), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, garbage.StatusCode);
    }

    [Fact]
    public async Task The_bot_settings_never_return_the_token_and_store_it_encrypted()
    {
        var settings = await _admin.GetOkAsync<BotSettingsResponse>("platform/bot");
        Assert.True(settings.TokenSet);
        using var raw = await _admin.GetAsync("platform/bot");
        Assert.DoesNotContain("sample-token", await raw.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        var stored = await _host.WithDbAsync(db => db.PlatformSettings.AsNoTracking().Select(s => s.BotTokenProtected).SingleAsync());
        Assert.DoesNotContain("sample-token", stored, StringComparison.Ordinal);
        await ApiClient.AssertProblemAsync(await _manager.GetAsync("platform/bot"), HttpStatusCode.Forbidden, "access.forbidden_role");
        var proxy = await _admin.PostOkAsync<BotSettingsResponse>("platform/bot", new UpdateBotSettingsRequest(null, "http://proxy.example:3128"));
        Assert.True((proxy.TokenSet, proxy.ProxySet) == (true, true));
        using var bad = await _admin.PostAsync("platform/bot", new UpdateBotSettingsRequest("no token here", "ftp://x"));
        var problem = await ApiClient.AssertProblemAsync(bad, HttpStatusCode.BadRequest, "validation.invalid_request");
        Assert.Equal(2, problem.GetProperty("errors").GetArrayLength());
    }

    [Fact]
    public async Task The_outbox_gives_up_on_a_chat_that_refuses_and_retries_other_failures()
    {
        await _host.WithDbAsync(async db =>
        {
            db.OutboundMessages.Add(OutboundMessage.Queue(Domain.Platform.Messenger.Bale, 7_000_311, "refused", _host.Clock.GetUtcNow()));
            db.OutboundMessages.Add(OutboundMessage.Queue(Domain.Platform.Messenger.Bale, 7_000_312, "later", _host.Clock.GetUtcNow()));
            return await db.SaveChangesAsync();
        });
        _bale.SendResult = m => m.ChatId == 7_000_311
            ? ChannelResult.Failure<bool>("sendMessage: 403 Forbidden", permanent: true)
            : ChannelResult.Failure<bool>("sendMessage: 429 Too Many Requests", retryAfter: TimeSpan.FromSeconds(7));
        try
        {
            await using var scope = _host.Factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<Outbox>().SendDueAsync(TestContext.Current.CancellationToken);
        }
        finally
        {
            _bale.SendResult = _ => ChannelResult.Success(true);
        }

        var messages = await _host.WithDbAsync(db => db.OutboundMessages.AsNoTracking().Where(m => m.ChatId == 7_000_311 || m.ChatId == 7_000_312).ToListAsync());
        var refused = Assert.Single(messages, m => m.ChatId == 7_000_311);
        Assert.Equal((OutboundStatus.Failed, null, 1), (refused.Status, refused.Text, refused.Attempts));
        var later = Assert.Single(messages, m => m.ChatId == 7_000_312);
        Assert.Equal(OutboundStatus.Pending, later.Status);
        // The database keeps microseconds.
        Assert.InRange(later.NextAttemptAt - _host.Clock.GetUtcNow(), TimeSpan.FromSeconds(7) - TimeSpan.FromMilliseconds(1), TimeSpan.FromSeconds(7));

        _host.Clock.Advance(TimeSpan.FromSeconds(7));
        await using (var scope = _host.Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<Outbox>().SendDueAsync(TestContext.Current.CancellationToken);
        }

        Assert.Single(_bale.TakeFor(7_000_312));
    }

    /// <summary>Verifies <paramref name="phone"/> in the bot for <paramref name="sender"/> and returns the account.</summary>
    private async Task<long> VerifyAsync(long sender, string phone, string firstName, string lastName)
    {
        await SendAsync(_bale.Contact(sender, phone, sender));
        await SendAsync(_bale.Text(sender, firstName));
        await SendAsync(_bale.Text(sender, lastName));
        _bale.TakeFor(sender);
        return await _host.WithDbAsync(db => db.MessengerAccounts.Where(a => a.ProviderUserId == sender && a.EndedAt == null)
            .Join(db.VerifiedPersons, a => a.PersonId, p => p.Id, (a, p) => p.UserAccountId!.Value)
            .SingleAsync());
    }

    private async Task<ApiClient> SignInWithBotAsync(long sender)
    {
        await SendAsync(_bale.Callback(sender, "s"));
        var token = TokenOf(Assert.Single(_bale.TakeFor(sender)));
        var browser = _host.CreateClient();
        await browser.GetSessionAsync();
        await browser.PostOkAsync<LoginResponse>("access/links/sign-in", new SignInLinkRequest(token));
        await browser.GetSessionAsync();
        return browser;
    }

    private static string TokenOf(OutgoingMessage message)
    {
        var url = Assert.Single(Assert.IsType<ChoiceKeyboard>(message.Keyboard).Rows.Single()).Url!;
        return url.Fragment[(url.Fragment.IndexOf("token=", StringComparison.Ordinal) + 6)..];
    }

    private async Task SendAsync(string update)
    {
        using var client = _host.CreateClient();
        using var response = await client.Http.PostAsync("api/buildinghub/v1/messengers/bale/updates/" + _secret, Json(update), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    private async Task<long> ResidentAsync(string name, string mobile)
    {
        var number = Interlocked.Increment(ref _apartments).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var apartment = (await _manager.PostOkAsync<ApartmentDetails>("buildings/sample-tower/apartments", new CreateApartmentRequest(number, 1, null, 80, 1, 1, 1m, From))).Apartment.Id;
        var party = (await _manager.PostOkAsync<SavePartyResponse>(PeopleData.Parties, PeopleData.Real(name, mobile))).Party.Id;
        await _manager.PostOkAsync<CreateTenureResponse>("buildings/sample-tower/people/tenures", PeopleData.Residency(apartment, From, null, party));
        return party;
    }
}
