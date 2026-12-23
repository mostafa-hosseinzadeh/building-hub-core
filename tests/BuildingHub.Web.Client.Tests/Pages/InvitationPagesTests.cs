using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Web.Client.Features.Access;
using BuildingHub.Web.Client.Features.People;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingHub.Web.Client.Tests.Pages;

/// <summary>People and invitations (R-0023 FR-6, FR-7, AC-5, AC-6, AC-8, AC-9; prototypes/m1t/parties.html,
/// verify.html). Synthetic data only.</summary>
public sealed class InvitationPagesTests() : ClientTestContext("en")
{
    private const string Parties = "buildings/sample-tower/people/parties";

    private static readonly PartySummary Reza = new(21, PartyKind.Real, "Reza", "Azmayeshi", null, "Reza Azmayeshi", "+989120000103", null, null, false, false);

    private void Person(PartySummary person, PartyInvitationResponse invitation)
    {
        Api.Json($"GET {Parties}/{person.Id}", person)
           .Json($"GET {Parties}/{person.Id}/invitation", invitation)
           .Json("GET buildings/sample-tower/people/tenures", new PagedList<TenureSummary>([], 1, 100, 0))
           .Json("GET buildings/sample-tower/access/role-assignments", Array.Empty<RoleAssignmentItem>());
    }

    [Fact]
    public async Task The_list_says_which_records_are_linked_wait_for_confirmation_or_have_no_mobile()
    {
        await SignInAsync(2, Role.Manager);
        Api.Json($"GET {Parties}", new PagedList<PartySummary>(
        [
            Reza,
            Reza with { Id = 22, DisplayName = "Zahra Sample", Linked = true },
            Reza with { Id = 23, DisplayName = "Reza Ghadimi", AwaitingConfirmation = true },
            Reza with { Id = 24, DisplayName = "Hasan Pishin", Mobile = null },
            new PartySummary(25, PartyKind.Legal, null, null, "Sample Lift Co", "Sample Lift Co", null, null, null, false, false),
        ], 1, 50, 5));

        var page = Render<PeoplePage>();

        page.WaitForAssertion(() => Assert.Contains("Sample Lift Co", page.Markup, StringComparison.Ordinal));
        var statuses = page.FindAll("tbody tr").Select(r => r.QuerySelectorAll("td")[3].TextContent.Trim()).ToList();
        Assert.Equal(["Invitation open", "Linked", "Needs your confirmation", "No mobile", "—"], statuses);
    }

    [Fact]
    public async Task Checking_a_mobile_shows_the_verified_name_and_fills_it_in_r0023_ac5()
    {
        await SignInAsync(2, Role.Manager);
        Api.Json($"GET {Parties}", new PagedList<PartySummary>([], 1, 50, 0))
           .Json($"POST {Parties}/lookup", new MobileLookupResponse(true, "Zahra", "Sample", 59));
        var page = Render<PeoplePage>();
        page.WaitForAssertion(() => Assert.Contains("Add person", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Add person");
        await TypeAsync(page, "Mobile (optional; needed for an invitation)", "09120000105");
        await ClickAsync(page, "Check the number");

        Assert.Contains("\"mobile\":\"09120000105\"", Api.Posts($"{Parties}/lookup").Single().Body, StringComparison.Ordinal);
        Assert.Contains("Zahra Sample verified this number", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Checks left today: 59", page.Markup, StringComparison.Ordinal);
        await ClickAsync(page, "This is the person");
        Assert.Equal("Zahra", page.FindComponents<Client.Components.TextField>().Single(f => f.Instance.Label == "First name").Instance.Value);
    }

    [Fact]
    public async Task A_mobile_verified_by_someone_else_is_left_out_and_the_daily_limit_is_explained()
    {
        await SignInAsync(2, Role.Manager);
        Api.Json($"GET {Parties}", new PagedList<PartySummary>([], 1, 50, 0))
           .Json($"POST {Parties}/lookup", new MobileLookupResponse(true, "Zahra", "Sample", 0));
        var page = Render<PeoplePage>();
        page.WaitForAssertion(() => Assert.Contains("Add person", page.Markup, StringComparison.Ordinal));
        await ClickAsync(page, "Add person");
        await TypeAsync(page, "Mobile (optional; needed for an invitation)", "09120000105");
        await ClickAsync(page, "Check the number");

        await ClickAsync(page, "No, someone else");

        Assert.Contains("saved without a mobile", page.Markup, StringComparison.Ordinal);
        Assert.Null(page.FindComponents<Client.Components.TextField>().Single(f => f.Instance.Label == "Mobile (optional; needed for an invitation)").Instance.Value);

        Api.Problem($"POST {Parties}/lookup", HttpStatusCode.TooManyRequests, ErrorCodes.LookupLimit);
        await TypeAsync(page, "Mobile (optional; needed for an invitation)", "09120000106");
        await ClickAsync(page, "Check the number");
        page.WaitForAssertion(() => Assert.Contains("today's limit of mobile number lookups", page.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_open_invitation_offers_the_bot_link_to_copy()
    {
        await SignInAsync(2, Role.Manager);
        JSInterop.Setup<bool>("buildingHub.copy", _ => true).SetResult(true);
        Person(Reza, new PartyInvitationResponse(21, PartyInvitationStatus.Open, "https://ble.ir/sample_hub_bot?start=sample-tower", null, null));
        var page = Render<PersonPage>(p => p.Add(x => x.Id, 21L));
        page.WaitForAssertion(() => Assert.Contains("Bot link to send", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Bot link to send");
        await ClickAsync(page, "Copy");

        var copied = JSInterop.Invocations["buildingHub.copy"].Single().Arguments[0] as string;
        Assert.StartsWith("Hello. To see your apartment's account in Sample Tower", copied, StringComparison.Ordinal);
        Assert.EndsWith(" https://ble.ir/sample_hub_bot?start=sample-tower", copied, StringComparison.Ordinal);
        Assert.Contains("Copied", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_acceptance_under_another_name_is_confirmed_by_the_manager_r0023_ac8()
    {
        await SignInAsync(2, Role.Manager);
        var awaiting = Reza with { AwaitingConfirmation = true };
        Person(awaiting, new PartyInvitationResponse(21, PartyInvitationStatus.AwaitingConfirmation, null, "Nasrin", "Farzi"));
        Api.Json($"POST {Parties}/21/confirm-link", new PartyInvitationResponse(21, PartyInvitationStatus.Linked, null, null, null));
        var page = Render<PersonPage>(p => p.Add(x => x.Id, 21L));
        page.WaitForAssertion(() => Assert.Contains("accepted the invitation as Nasrin Farzi, but you recorded Reza Azmayeshi", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "This is the person: link");

        Assert.Single(Api.Posts($"{Parties}/21/confirm-link"));
        page.WaitForAssertion(() => Assert.Contains("The record is linked.", page.Markup, StringComparison.Ordinal));
        Assert.Equal(2, Api.Requests.Count(r => r.Method == "GET" && r.Path == $"{Parties}/21"));
    }

    [Fact]
    public async Task Releasing_a_number_sends_the_new_mobile_r0023_ac6()
    {
        await SignInAsync(2, Role.Manager);
        Person(Reza with { Linked = true }, new PartyInvitationResponse(21, PartyInvitationStatus.Linked, null, null, null));
        Api.Json($"POST {Parties}/21/release-number", new PartyInvitationResponse(21, PartyInvitationStatus.Open, null, null, null));
        var page = Render<PersonPage>(p => p.Add(x => x.Id, 21L));
        page.WaitForAssertion(() => Assert.Contains("The number no longer belongs to this person", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "The number no longer belongs to this person");
        await TypeAsync(page, "New mobile (if you know it)", "09120000130");
        await ClickAsync(page, "Record");

        Assert.Contains("\"newMobile\":\"09120000130\"", Api.Posts($"{Parties}/21/release-number").Single().Body, StringComparison.Ordinal);
        page.WaitForAssertion(() => Assert.Contains("The number is released.", page.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_declined_invitation_is_sent_again_r0023_ac9()
    {
        await SignInAsync(2, Role.Manager);
        Person(Reza, new PartyInvitationResponse(21, PartyInvitationStatus.Declined, null, null, null));
        Api.Json($"POST {Parties}/21/invite-again", new PartyInvitationResponse(21, PartyInvitationStatus.Open, null, null, null));
        var page = Render<PersonPage>(p => p.Add(x => x.Id, 21L));
        page.WaitForAssertion(() => Assert.Contains("declined the invitation", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Invite again");

        Assert.Single(Api.Posts($"{Parties}/21/invite-again"));
        page.WaitForAssertion(() => Assert.Contains("The invitation is open again.", page.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_auditor_sees_the_invitation_but_neither_its_actions_nor_the_auditor_role()
    {
        await SignInAsync(3, Role.Auditor);
        Person(Reza, new PartyInvitationResponse(21, PartyInvitationStatus.Declined, null, null, null));

        var page = Render<PersonPage>(p => p.Add(x => x.Id, 21L));

        page.WaitForAssertion(() => Assert.Contains("declined the invitation", page.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Invite again", page.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Auditor role", page.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Merge into another record", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_manager_gives_the_auditor_role_to_a_person_record()
    {
        await SignInAsync(2, Role.Manager);
        Person(Reza, new PartyInvitationResponse(21, PartyInvitationStatus.NotInvitable, null, null, null));
        Api.Json("POST buildings/sample-tower/access/role-assignments", new RoleAssignmentItem(5, null, 21, Role.Auditor, new DateOnly(2026, 12, 19), null));
        var page = Render<PersonPage>(p => p.Add(x => x.Id, 21L));
        page.WaitForAssertion(() => Assert.Contains("has no auditor role here", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Give auditor role");
        await ClickAsync(page, "Give auditor role");

        var body = Api.Posts("buildings/sample-tower/access/role-assignments").Single().Body;
        Assert.Contains("\"partyId\":21", body, StringComparison.Ordinal);
        Assert.Contains("\"role\":\"Auditor\"", body, StringComparison.Ordinal);
        page.WaitForAssertion(() => Assert.Contains("The role is given.", page.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_duplicate_is_merged_into_a_record_of_the_same_kind_after_confirmation()
    {
        await SignInAsync(2, Role.Manager);
        JSInterop.Setup<bool>("confirm", _ => true).SetResult(true);
        Person(Reza, new PartyInvitationResponse(21, PartyInvitationStatus.Open, null, null, null));
        var kept = Reza with { Id = 30, DisplayName = "Reza Azmayeshi (2)" };
        Api.Json($"GET {Parties}", new PagedList<PartySummary>(
            [Reza, kept, new PartySummary(31, PartyKind.Legal, null, null, "Reza Co", "Reza Co", null, null, null, false, false)], 1, 20, 3))
           .Json($"POST {Parties}/21/merge", kept);
        var page = Render<PersonPage>(p => p.Add(x => x.Id, 21L));
        page.WaitForAssertion(() => Assert.Contains("Merge into another record", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Merge into another record");
        await ClickAsync(page, "Search");

        var options = page.FindAll("[role=dialog] input[type=radio]");
        Assert.Single(options);
        await options[0].ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "on" });
        await ClickAsync(page, "Merge");

        Assert.Contains("\"intoId\":30", Api.Posts($"{Parties}/21/merge").Single().Body, StringComparison.Ordinal);
        Assert.EndsWith("sample-tower/people/30", Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_company_is_merged_with_a_code()
    {
        await SignInAsync(2, Role.Manager);
        JSInterop.Setup<bool>("confirm", _ => true).SetResult(true);
        var company = new PartySummary(21, PartyKind.Legal, null, null, "Sample Lift", "Sample Lift", null, null, null, false, false);
        Person(company, new PartyInvitationResponse(21, PartyInvitationStatus.NotInvitable, null, null, null));
        var kept = company with { Id = 30, DisplayName = "Sample Lift Co" };
        Api.Json($"GET {Parties}", new PagedList<PartySummary>([company, kept], 1, 20, 2)).Json($"POST {Parties}/21/merge", kept);
        var page = Render<PersonPage>(p => p.Add(x => x.Id, 21L));
        page.WaitForAssertion(() => Assert.Contains("Merge into another record", page.Markup, StringComparison.Ordinal));
        await ClickAsync(page, "Merge into another record");
        await ClickAsync(page, "Search");
        await page.Find("[role=dialog] input[type=radio]").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "on" });

        await ClickAsync(page, "Merge");
        Assert.Empty(Api.Posts($"{Parties}/21/merge"));

        await TypeAsync(page, "The app's six-digit code", "123456");
        await ClickAsync(page, "Merge");
        Assert.Contains("\"totpCode\":\"123456\"", Api.Posts($"{Parties}/21/merge").Single().Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_invited_person_accepts_and_enters_the_building()
    {
        await SignInAsync(4);
        Api.Json("GET access/invitations", new[]
            {
                new InvitationItem(21, "sample-tower", "Sample Tower", [Role.Owner], "Reza", "Azmayeshi", InvitationState.Open),
                new InvitationItem(40, "test-complex", "Test Complex", [Role.Resident], "Reza", "Azmayeshi", InvitationState.AwaitingConfirmation),
            })
           .Json("POST access/invitations/21/accept", new AcceptInvitationResponse(AcceptOutcome.Joined, "sample-tower"));
        var page = Render<InvitationsPage>();
        page.WaitForAssertion(() => Assert.Contains("Test Complex", page.Markup, StringComparison.Ordinal));
        Assert.Contains("Roles: Owner", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Recorded as: Reza Azmayeshi", page.Markup, StringComparison.Ordinal);
        Assert.Contains("waiting for the building's manager", page.Markup, StringComparison.Ordinal);

        await ClickAsync(page, "Accept");

        Assert.Single(Api.Posts("access/invitations/21/accept"));
        Assert.EndsWith("/sample-tower", Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_acceptance_under_another_name_waits_and_a_decline_is_confirmed()
    {
        await SignInAsync(4);
        JSInterop.Setup<bool>("confirm", _ => true).SetResult(true);
        Api.Json("GET access/invitations", new[] { new InvitationItem(21, "sample-tower", "Sample Tower", [Role.Owner], "Reza", "Ghadimi", InvitationState.Open) })
           .Json("POST access/invitations/21/accept", new AcceptInvitationResponse(AcceptOutcome.AwaitingConfirmation, null))
           .On("POST access/invitations/21/decline", _ => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = Render<InvitationsPage>();
        page.WaitForAssertion(() => Assert.Contains("Accept", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Accept");
        page.WaitForAssertion(() => Assert.Contains("so its manager confirms first", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Decline");
        Assert.Single(Api.Posts("access/invitations/21/decline"));
        page.WaitForAssertion(() => Assert.Contains("You declined the invitation of Sample Tower.", page.Markup, StringComparison.Ordinal));
    }
}
