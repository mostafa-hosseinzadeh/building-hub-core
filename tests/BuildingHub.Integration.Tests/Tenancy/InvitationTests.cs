using System.Net;
using BuildingHub.Application.Access;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Domain.Identity;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using BuildingHub.Integration.Tests.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingHub.Integration.Tests.Tenancy;

/// <summary>
/// Verified persons, memberships and invitations (ADR 0021 points 1, 4 to 6 and 11; R-0023 FR-6, FR-7, AC-6, AC-8,
/// AC-9), and the faults of ADR 0021's table that do not need the bot (faults 4 and 9 are covered by PartyTests and
/// AccountTests). Two buildings, synthetic people only.
/// </summary>
public sealed class InvitationTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string OtherRoute = "other-tower";
    private const string OtherParties = $"buildings/{OtherRoute}/people/parties";
    private const string Password = "invitee-pass-4471-k";
    private static readonly DateOnly From = new(2026, 3, 21);
    private static int _users;
    private static int _apartments = 100;
    private AppHost _host = null!;
    private ApiClient _manager = null!;
    private ApiClient _otherManager = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        await SetupData.RunAsync(_host);
        var other = await SetupData.CreateAccountAsync(_host, new NewAccount("othermanager", "Sample Other Manager", "+98 912 000 0090", null, SetupData.ManagerPassword));
        await SetupData.CreateBuildingAsync(_host, other, SetupData.Building(OtherRoute, "Other Tower"));
        _manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
        _otherManager = await StaffAccounts.SignInAsync(_host, "othermanager", SetupData.ManagerPassword);
    }

    public async ValueTask DisposeAsync()
    {
        _manager.Dispose();
        _otherManager.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    [Trait("AC", "R-0023.AC-8")]
    [Trait("Fault", "ADR-0021.3")]
    public async Task An_acceptance_under_another_name_gives_no_access_until_the_manager_confirms()
    {
        var party = await ResidentAsync(_manager, PeopleData.Parties, "Reza Azmayeshi", "+989120000003");
        var (userName, user) = await VerifiedUserAsync("+989120000003", "Nasrin", "Farzi");

        var invitation = Assert.Single(await user.GetOkAsync<List<InvitationItem>>("access/invitations"));
        Assert.Equal((party, SetupData.Route, "Reza", "Azmayeshi", InvitationState.Open), (invitation.PartyId, invitation.Route, invitation.RecordedFirstName, invitation.RecordedLastName, invitation.State));
        Assert.Equal([Role.Resident], invitation.Roles);

        var accepted = await user.PostOkAsync<AcceptInvitationResponse>($"access/invitations/{party}/accept", null);

        Assert.Equal(AcceptOutcome.AwaitingConfirmation, accepted.Outcome);
        await ApiClient.AssertProblemAsync(await user.GetAsync("buildings/sample-tower/access/session"), HttpStatusCode.NotFound, "tenancy.building_not_found");
        Assert.Equal(InvitationState.AwaitingConfirmation, Assert.Single(await user.GetOkAsync<List<InvitationItem>>("access/invitations")).State);
        var waiting = await _manager.GetOkAsync<PartyInvitationResponse>($"{PeopleData.Parties}/{party}/invitation");
        Assert.Equal((PartyInvitationStatus.AwaitingConfirmation, "Nasrin", "Farzi"), (waiting.Status, waiting.VerifiedFirstName, waiting.VerifiedLastName));
        var summary = await _manager.GetOkAsync<PartySummary>($"{PeopleData.Parties}/{party}");
        Assert.True(summary.AwaitingConfirmation);
        Assert.False(summary.Linked);

        var confirmed = await _manager.PostOkAsync<PartyInvitationResponse>($"{PeopleData.Parties}/{party}/confirm-link", null);

        Assert.Equal(PartyInvitationStatus.Linked, confirmed.Status);
        using var member = await StaffAccounts.SignInAsync(_host, userName, Password);
        Assert.Contains(Role.Resident, (await member.GetOkAsync<BuildingSessionResponse>("buildings/sample-tower/access/session")).Roles);
        Assert.Equal("Nasrin Farzi", (await _manager.GetOkAsync<PartySummary>($"{PeopleData.Parties}/{party}")).DisplayName);
        using var again = await _manager.PostAsync($"{PeopleData.Parties}/{party}/confirm-link", null);
        await ApiClient.AssertProblemAsync(again, HttpStatusCode.Conflict, "tenancy.nothing_to_confirm");
    }

    [Fact]
    public async Task An_acceptance_under_the_recorded_name_links_the_record_and_gives_access_at_once()
    {
        var party = await ResidentAsync(_manager, PeopleData.Parties, "علی کریمی", "+989120000011");
        var (_, user) = await VerifiedUserAsync("+989120000011", "علي", "كريمي");

        var accepted = await user.PostOkAsync<AcceptInvitationResponse>($"access/invitations/{party}/accept", null);

        Assert.Equal((AcceptOutcome.Joined, SetupData.Route), (accepted.Outcome, accepted.Route));
        // The session was renewed with the new membership, so the user stays signed in.
        Assert.Contains(Role.Resident, (await user.GetOkAsync<BuildingSessionResponse>("buildings/sample-tower/access/session")).Roles);
        Assert.Contains((await user.GetSessionAsync()).Buildings, b => b.Route == SetupData.Route);
        Assert.Empty(await user.GetOkAsync<List<InvitationItem>>("access/invitations"));
        Assert.Equal(PartyInvitationStatus.Linked, (await _manager.GetOkAsync<PartyInvitationResponse>($"{PeopleData.Parties}/{party}/invitation")).Status);

        var events = await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.Action == "tenancy.invitation_accepted" || e.Action == "tenancy.invitation_answered")
            .Select(e => new { e.Action, e.TenantId }).ToListAsync());
        Assert.Contains(events, e => e.Action == "tenancy.invitation_accepted" && e.TenantId != null);
        Assert.Contains(events, e => e.Action == "tenancy.invitation_answered" && e.TenantId == null);
    }

    [Fact]
    [Trait("AC", "R-0023.AC-9")]
    public async Task A_declined_invitation_leaves_the_record_editable_and_shows_again_when_the_manager_invites_again()
    {
        var party = await ResidentAsync(_manager, PeopleData.Parties, "Sample Decliner", "+989120000012");
        var (_, user) = await VerifiedUserAsync("+989120000012", "Sample", "Decliner");

        using (var declined = await user.PostAsync($"access/invitations/{party}/decline", null))
        {
            Assert.Equal(HttpStatusCode.NoContent, declined.StatusCode);
        }

        Assert.Empty(await user.GetOkAsync<List<InvitationItem>>("access/invitations"));
        Assert.Equal(PartyInvitationStatus.Declined, (await _manager.GetOkAsync<PartyInvitationResponse>($"{PeopleData.Parties}/{party}/invitation")).Status);
        using (var late = await user.PostAsync($"access/invitations/{party}/accept", null))
        {
            await ApiClient.AssertProblemAsync(late, HttpStatusCode.Conflict, "tenancy.invitation_not_open");
        }

        var edited = await _manager.PostOkAsync<SavePartyResponse>($"{PeopleData.Parties}/{party}/update", PeopleData.Real("Sample Decliner-Two", "+989120000012"));
        Assert.Equal("Sample Decliner-Two", edited.Party.DisplayName);

        var invited = await _manager.PostOkAsync<PartyInvitationResponse>($"{PeopleData.Parties}/{party}/invite-again", null);

        Assert.Equal(PartyInvitationStatus.Open, invited.Status);
        Assert.Equal("Decliner-Two", Assert.Single(await user.GetOkAsync<List<InvitationItem>>("access/invitations")).RecordedLastName);
        await _manager.PostOkAsync<SavePartyResponse>($"{PeopleData.Parties}/{party}/update", PeopleData.Real("Sample Decliner", "+989120000012"));
        Assert.Equal(AcceptOutcome.Joined, (await user.PostOkAsync<AcceptInvitationResponse>($"access/invitations/{party}/accept", null)).Outcome);
    }

    [Fact]
    [Trait("AC", "R-0023.AC-6")]
    [Trait("Fault", "ADR-0021.1")]
    [Trait("Fault", "ADR-0021.8")]
    public async Task A_number_that_no_longer_belongs_to_the_person_ends_their_access_here_only()
    {
        var party = await ResidentAsync(_manager, PeopleData.Parties, "Sample Mover", "+989120000013");
        var otherParty = await ResidentAsync(_otherManager, OtherParties, "Sample Mover", "+989120000013");
        var (userName, user) = await VerifiedUserAsync("+989120000013", "Sample", "Mover");
        await user.PostOkAsync<AcceptInvitationResponse>($"access/invitations/{party}/accept", null);
        await user.PostOkAsync<AcceptInvitationResponse>($"access/invitations/{otherParty}/accept", null);
        Assert.Equal(2, (await user.GetSessionAsync()).Buildings.Count);

        // The manager cannot point a linked record at another number (fault 1).
        using (var refused = await _manager.PostAsync($"{PeopleData.Parties}/{party}/update", PeopleData.Real("Sample Mover", "+989120000014")))
        {
            await ApiClient.AssertProblemAsync(refused, HttpStatusCode.BadRequest, "validation.invalid_request");
        }

        var released = await _manager.PostOkAsync<PartyInvitationResponse>($"{PeopleData.Parties}/{party}/release-number", new ReleaseNumberRequest("0912 000 0014"));

        Assert.Equal(PartyInvitationStatus.Open, released.Status);
        using var member = await StaffAccounts.SignInAsync(_host, userName, Password);
        await ApiClient.AssertProblemAsync(await member.GetAsync("buildings/sample-tower/access/session"), HttpStatusCode.NotFound, "tenancy.building_not_found");
        Assert.Contains(Role.Resident, (await member.GetOkAsync<BuildingSessionResponse>($"buildings/{OtherRoute}/access/session")).Roles);
        Assert.Equal(OtherRoute, Assert.Single((await member.GetSessionAsync()).Buildings).Route);
        Assert.Empty(await member.GetOkAsync<List<InvitationItem>>("access/invitations"));

        var record = await _manager.GetOkAsync<PartySummary>($"{PeopleData.Parties}/{party}");
        Assert.Equal((false, "+989120000014", "Sample Mover"), (record.Linked, record.Mobile, record.DisplayName));
        Assert.Single((await _manager.GetOkAsync<PagedList<TenureSummary>>($"buildings/sample-tower/people/tenures?partyId={party}")).Items);
        // The verified person and their account keep their own number; nothing about them changed.
        var account = await _host.WithDbAsync(db => db.Users.AsNoTracking().SingleAsync(u => u.UserName == userName));
        Assert.Equal("+989120000013", account.PhoneNumber);
        var audit = await _host.WithDbAsync(db => db.AuditEvents.AsNoTracking().SingleAsync(e => e.Action == "parties.number_released"));
        Assert.DoesNotContain("912000001", audit.Changes, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Fault", "ADR-0021.2")]
    [Trait("Fault", "ADR-0021.7")]
    public async Task Each_building_keeps_its_own_record_of_a_person()
    {
        var mine = await PeopleData.PersonAsync(_manager, "Sample Shared", "+989120000015");
        var theirs = (await _otherManager.PostOkAsync<SavePartyResponse>(OtherParties, PeopleData.Real("Sample Different", "+989120000015"))).Party.Id;

        await _manager.PostOkAsync<SavePartyResponse>($"{PeopleData.Parties}/{mine}/update", PeopleData.Real("Sample Renamed", "+989120000016"));

        var other = await _otherManager.GetOkAsync<PartySummary>($"{OtherParties}/{theirs}");
        Assert.Equal(("Sample Different", "+989120000015"), (other.DisplayName, other.Mobile));
        await ApiClient.AssertProblemAsync(await _manager.GetAsync($"{PeopleData.Parties}/{theirs}"), HttpStatusCode.NotFound, "http.not_found");
        await ApiClient.AssertProblemAsync(await _manager.GetAsync($"{PeopleData.Parties}/{theirs}/invitation"), HttpStatusCode.NotFound, "http.not_found");
    }

    [Fact]
    [Trait("AC", "R-0023.AC-13")]
    public async Task Invitations_are_only_for_the_verified_holder_of_the_number()
    {
        var party = await ResidentAsync(_manager, PeopleData.Parties, "Sample Holder", "+989120000017");
        await StaffAccounts.CreateAsync(_host, "unverified", null);
        using var stranger = await StaffAccounts.SignInAsync(_host, "unverified", StaffAccounts.Password);

        await ApiClient.AssertProblemAsync(await stranger.GetAsync("access/invitations"), HttpStatusCode.Conflict, "tenancy.verification_required");
        using (var accept = await stranger.PostAsync($"access/invitations/{party}/accept", null))
        {
            await ApiClient.AssertProblemAsync(accept, HttpStatusCode.Conflict, "tenancy.verification_required");
        }

        var (_, other) = await VerifiedUserAsync("+989120000018", "Sample", "Holder");
        Assert.Empty(await other.GetOkAsync<List<InvitationItem>>("access/invitations"));
        using var notTheirs = await other.PostAsync($"access/invitations/{party}/accept", null);
        await ApiClient.AssertProblemAsync(notTheirs, HttpStatusCode.Conflict, "tenancy.invitation_not_open");
    }

    [Fact]
    public async Task Only_a_person_with_a_mobile_and_a_role_is_an_invitation_and_the_manager_gets_the_bot_link()
    {
        var withoutRole = await PeopleData.PersonAsync(_manager, "Sample Roleless", "+989120000019");
        var withoutMobile = await ResidentAsync(_manager, PeopleData.Parties, "Sample Unreachable", null);
        var (_, user) = await VerifiedUserAsync("+989120000019", "Sample", "Roleless");

        Assert.Empty(await user.GetOkAsync<List<InvitationItem>>("access/invitations"));
        foreach (var party in new[] { withoutRole, withoutMobile })
        {
            Assert.Equal(PartyInvitationStatus.NotInvitable, (await _manager.GetOkAsync<PartyInvitationResponse>($"{PeopleData.Parties}/{party}/invitation")).Status);
            using var refused = await _manager.PostAsync($"{PeopleData.Parties}/{party}/invite-again", null);
            await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Conflict, "tenancy.not_invitable");
        }

        // An auditor assignment is a role too.
        await _manager.PostOkAsync<RoleAssignmentItem>("buildings/sample-tower/access/role-assignments", new AssignBuildingRoleRequest(withoutRole, Role.Auditor, From, null));
        Assert.Equal([Role.Auditor], Assert.Single(await user.GetOkAsync<List<InvitationItem>>("access/invitations")).Roles);
        Assert.Null((await _manager.GetOkAsync<PartyInvitationResponse>($"{PeopleData.Parties}/{withoutRole}/invitation")).BotLink);

        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        await admin.PostOkAsync<PlatformSettingsResponse>("platform/settings", new UpdatePlatformSettingsRequest(60, Messenger.Bale, "sample_hub_bot"));
        var invitation = await _manager.GetOkAsync<PartyInvitationResponse>($"{PeopleData.Parties}/{withoutRole}/invitation");
        Assert.Equal((PartyInvitationStatus.Open, "https://ble.ir/sample_hub_bot?start=sample-tower"), (invitation.Status, invitation.BotLink));
    }

    [Fact]
    public async Task Invitation_actions_are_the_managers_and_a_member_without_an_active_membership_has_no_access()
    {
        var party = await ResidentAsync(_manager, PeopleData.Parties, "Sample Guarded", "+989120000020");
        await StaffAccounts.CreateAsync(_host, "auditor", Domain.Access.Role.Auditor);
        using var auditor = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);

        Assert.Equal(PartyInvitationStatus.Open, (await auditor.GetOkAsync<PartyInvitationResponse>($"{PeopleData.Parties}/{party}/invitation")).Status);
        foreach (var action in new[] { "invite-again", "confirm-link" })
        {
            using var refused = await auditor.PostAsync($"{PeopleData.Parties}/{party}/{action}", null);
            await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Forbidden, "access.forbidden_role");
        }

        using (var release = await auditor.PostAsync($"{PeopleData.Parties}/{party}/release-number", new ReleaseNumberRequest(null)))
        {
            await ApiClient.AssertProblemAsync(release, HttpStatusCode.Forbidden, "access.forbidden_role");
        }

        // The manager's own access depends on the membership too (owner's decision at the start of step T.3a).
        await _host.WithDbAsync(async db =>
        {
            var auditorId = await db.Users.Where(u => u.UserName == "auditor").Select(u => u.Id).SingleAsync();
            var membership = await db.Memberships.SingleAsync(m => m.UserId == auditorId);
            membership.MoveTo(Domain.Tenancy.MembershipStatus.Removed);
            return await db.SaveChangesAsync();
        });
        await ApiClient.AssertProblemAsync(await auditor.GetAsync("buildings/sample-tower/access/session"), HttpStatusCode.NotFound, "tenancy.building_not_found");
    }

    /// <summary>A record with a residency in a new apartment of the manager's building, so that it gives the resident
    /// role.</summary>
    private static async Task<long> ResidentAsync(ApiClient manager, string parties, string name, string? mobile)
    {
        var building = parties[..parties.IndexOf("/people/", StringComparison.Ordinal)];
        var number = Interlocked.Increment(ref _apartments).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var apartment = (await manager.PostOkAsync<ApartmentDetails>($"{building}/apartments", new CreateApartmentRequest(number, 1, null, 80, 1, 1, 1m, From))).Apartment.Id;
        var party = (await manager.PostOkAsync<SavePartyResponse>(parties, PeopleData.Real(name, mobile))).Party.Id;
        await manager.PostOkAsync<CreateTenureResponse>($"{building}/people/tenures", PeopleData.Residency(apartment, From, null, party));
        return party;
    }

    /// <summary>An account with a password whose mobile is verified, as the bot or the administrator's manual
    /// verification leaves it, signed in.</summary>
    private async Task<(string UserName, ApiClient Client)> VerifiedUserAsync(string mobile, string firstName, string lastName)
    {
        await using var scope = _host.Factory.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IUserAccounts>();
        var userName = "invitee" + Interlocked.Increment(ref _users).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var userId = (await accounts.CreateAsync(new NewAccount(userName, $"{firstName} {lastName}", mobile, null, Password), CancellationToken.None)).Value;
        await _host.WithDbAsync(async db =>
        {
            var person = VerifiedPerson.Create(mobile, firstName, lastName, _host.Clock.GetUtcNow()).Value;
            person.AttachAccount(userId);
            db.VerifiedPersons.Add(person);
            return await db.SaveChangesAsync();
        });
        return (userName, await StaffAccounts.SignInAsync(_host, userName, Password));
    }
}
