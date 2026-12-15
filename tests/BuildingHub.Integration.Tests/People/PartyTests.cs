using System.Net;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static BuildingHub.Integration.Tests.People.PeopleData;

namespace BuildingHub.Integration.Tests.People;

/// <summary>A building's records of people and companies (ADR 0021, R-0002 FR-1, R-0023 FR-6, FR-9b).</summary>
public sealed class PartyTests(DatabaseFixture database) : IAsyncLifetime
{
    private AppHost _host = null!;
    private ApiClient _manager = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        await SetupData.RunAsync(_host);
        _manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
    }

    public async ValueTask DisposeAsync()
    {
        _manager.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task The_manager_records_a_person_and_the_audit_event_holds_no_contact_details()
    {
        var created = (await _manager.PostOkAsync<SavePartyResponse>(Parties, Real("Sample Owner", "۰۹۱۲ ۰۰۰ ۰۰۵۵", "owner@example.org", "0012345679"))).Party;

        Assert.Equal(("Sample", "Owner", "Sample Owner"), (created.FirstName, created.LastName, created.DisplayName));
        Assert.Equal(("+989120000055", "0012345679"), (created.Mobile, created.NationalCode));
        Assert.False(created.Linked);
        var audit = await _host.WithDbAsync(db => db.AuditEvents.AsNoTracking().SingleAsync(e => e.Action == "parties.party_created"));
        Assert.Equal("Manager", audit.ActingRole);
        Assert.DoesNotContain("0055", audit.Changes, StringComparison.Ordinal);
        Assert.DoesNotContain("0012345679", audit.Changes, StringComparison.Ordinal);
        Assert.DoesNotContain("example.org", audit.Changes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_company_is_recorded_with_its_legal_name_and_national_id()
    {
        var created = (await _manager.PostOkAsync<SavePartyResponse>(Parties, new SavePartyRequest(PartyKind.Legal, null, null, "Sample Lift Co", null, "10100000006", null))).Party;

        Assert.Equal((PartyKind.Legal, "Sample Lift Co", "10100000006"), (created.Kind, created.DisplayName, created.NationalCode));
    }

    [Fact]
    public async Task An_update_records_which_fields_changed()
    {
        var id = await PersonAsync(_manager, "Sample Owner");

        var updated = (await _manager.PostOkAsync<SavePartyResponse>($"{Parties}/{id}/update", Real("Sample Owner", "09120000056"))).Party;

        Assert.Equal("+989120000056", updated.Mobile);
        var audit = await _host.WithDbAsync(db => db.AuditEvents.AsNoTracking().SingleAsync(e => e.Action == "parties.party_updated"));
        Assert.Contains("\"mobile\"", audit.Changes, StringComparison.Ordinal);
        Assert.DoesNotContain("0056", audit.Changes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Records_are_found_by_name_mobile_or_national_code()
    {
        await _manager.PostOkAsync<SavePartyResponse>(Parties, Real("Sample Owner", "09120000057", nationalCode: "0123456789"));
        await PersonAsync(_manager, "Other Party");

        var byName = await _manager.GetOkAsync<PagedList<PartySummary>>($"{Parties}?search=sample&sort=name");
        var byMobile = await _manager.GetOkAsync<PagedList<PartySummary>>($"{Parties}?search=%2B989120000057");
        var byCode = await _manager.GetOkAsync<PagedList<PartySummary>>($"{Parties}?search=0123456789");

        Assert.Equal("Sample Owner", Assert.Single(byName.Items).DisplayName);
        Assert.Equal("Sample Owner", Assert.Single(byMobile.Items).DisplayName);
        Assert.Equal("Sample Owner", Assert.Single(byCode.Items).DisplayName);
    }

    [Fact]
    public async Task Invalid_values_are_field_errors()
    {
        using var response = await _manager.PostAsync(Parties, new SavePartyRequest(PartyKind.Real, "", "Owner", null, "abc", "0012345678", null));

        var problem = await ApiClient.AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation.invalid_request");
        Assert.Equal(["firstName", "mobile", "nationalCode"], problem.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("field").GetString()).Order());
    }

    [Fact]
    public async Task A_national_code_another_record_has_is_warned_about_not_refused()
    {
        var first = await _manager.PostOkAsync<SavePartyResponse>(Parties, Real("Sample Owner", nationalCode: "0012345679"));

        var second = await _manager.PostOkAsync<SavePartyResponse>(Parties, Real("Sample Duplicate", nationalCode: "001-234567-9"));

        Assert.Empty(first.SameNationalCode);
        Assert.Equal(first.Party.Id, Assert.Single(second.SameNationalCode).Id);
    }

    [Fact]
    [Trait("AC", "R-0023.AC-7")]
    public async Task A_linked_records_name_is_refused_and_an_unlinked_records_change_is_saved()
    {
        var linked = await PersonAsync(_manager, "Reza Azmayeshi", "09120000003");
        var unlinked = await PersonAsync(_manager, "Sample Tenant");
        var userId = await StaffAccounts.CreateAsync(_host, "reza", null);
        await LinkAsync(_host, linked, userId);

        using var refused = await _manager.PostAsync($"{Parties}/{linked}/update", Real("Nasrin Farzi"));
        var saved = await _manager.PostOkAsync<SavePartyResponse>($"{Parties}/{unlinked}/update", Real("Sample Renamed"));

        var problem = await ApiClient.AssertProblemAsync(refused, HttpStatusCode.BadRequest, "validation.invalid_request");
        Assert.Contains(problem.GetProperty("errors").EnumerateArray(), e => e.GetProperty("code").GetString() == "parties.name_change_not_allowed");
        Assert.Equal("Sample Renamed", saved.Party.DisplayName);
        Assert.Equal(1, await _host.WithDbAsync(db => db.AuditEvents.AsNoTracking().CountAsync(e => e.Action == "parties.party_updated")));
    }

    [Fact]
    [Trait("AC", "R-0023.AC-5")]
    public async Task A_lookup_shows_only_the_verified_persons_name_is_audited_and_is_limited_per_day()
    {
        await VerifiedPersonAsync(_host, "+989120000001", "Sample", "Verified");
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        await admin.PostOkAsync<PlatformSettingsResponse>("platform/settings", new UpdatePlatformSettingsRequest(3, Messenger.Bale, null));

        var found = await _manager.PostOkAsync<MobileLookupResponse>($"{Parties}/lookup", new MobileLookupRequest("0912 000 0001"));
        var missing = await _manager.PostOkAsync<MobileLookupResponse>($"{Parties}/lookup", new MobileLookupRequest("09120000999"));
        var last = await _manager.PostOkAsync<MobileLookupResponse>($"{Parties}/lookup", new MobileLookupRequest("09120000001"));
        using var over = await _manager.PostAsync($"{Parties}/lookup", new MobileLookupRequest("09120000001"));

        Assert.Equal(new MobileLookupResponse(true, "Sample", "Verified", 2), found);
        Assert.Equal(new MobileLookupResponse(false, null, null, 1), missing);
        Assert.Equal(0, last.RemainingToday);
        await ApiClient.AssertProblemAsync(over, HttpStatusCode.TooManyRequests, "tenancy.lookup_limit");
        var audits = await _host.WithDbAsync(db => db.AuditEvents.AsNoTracking().Where(e => e.Action == "parties.mobile_lookup").ToListAsync());
        Assert.Equal(3, audits.Count);
        Assert.All(audits, a => Assert.DoesNotContain("9120000", a.Changes, StringComparison.Ordinal));
    }

    [Fact]
    [Trait("AC", "R-0023.AC-5")]
    public async Task The_default_limit_refuses_the_61st_lookup_of_the_day()
    {
        for (var i = 0; i < 60; i++)
        {
            await _manager.PostOkAsync<MobileLookupResponse>($"{Parties}/lookup", new MobileLookupRequest("09120000999"));
        }

        using var over = await _manager.PostAsync($"{Parties}/lookup", new MobileLookupRequest("09120000999"));

        await ApiClient.AssertProblemAsync(over, HttpStatusCode.TooManyRequests, "tenancy.lookup_limit");
    }

    [Fact]
    public async Task Only_the_manager_looks_up_mobiles()
    {
        await StaffAccounts.CreateAsync(_host, "auditor", Domain.Access.Role.Auditor);
        using var auditor = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);

        using var refused = await auditor.PostAsync($"{Parties}/lookup", new MobileLookupRequest("09120000001"));

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    [Fact]
    public async Task Merging_moves_tenures_and_the_link_to_the_survivor_and_adds_up_shares()
    {
        var apartment = await ApartmentAsync(_host, "5");
        var survivor = await PersonAsync(_manager, "Sample Owner");
        var duplicate = await PersonAsync(_manager, "Sample Ownr", "09120000058");
        var other = await PersonAsync(_manager, "Other Owner");
        await _manager.PostOkAsync<CreateTenureResponse>("buildings/sample-tower/people/tenures", Ownership(apartment, Farvardin1403, new(survivor, 30m), new(duplicate, 20m), new(other, 50m)));
        await _manager.PostOkAsync<CreateTenureResponse>("buildings/sample-tower/people/tenures", Residency(apartment, Farvardin1403, contactId: duplicate));
        var userId = await StaffAccounts.CreateAsync(_host, "ownr", null);
        await LinkAsync(_host, duplicate, userId);

        var merged = await _manager.PostOkAsync<PartySummary>($"{Parties}/{duplicate}/merge", new MergePartiesRequest(survivor));

        Assert.True(merged.Linked);
        var tenures = (await _manager.GetOkAsync<PagedList<TenureSummary>>($"buildings/sample-tower/people/tenures?apartmentId={apartment}")).Items;
        var ownership = Assert.Single(tenures, t => t.Kind == TenureKind.Ownership);
        Assert.Equal([(other, 50m), (survivor, 50m)], ownership.CoOwners.Select(c => (c.PartyId, c.SharePercent)).OrderBy(c => c.PartyId == other ? 0 : 1));
        Assert.Equal(survivor, Assert.Single(tenures, t => t.Kind == TenureKind.Residency).ContactPartyId);
        await ApiClient.AssertProblemAsync(await _manager.GetAsync($"{Parties}/{duplicate}"), HttpStatusCode.NotFound, "http.not_found");
        Assert.Equal(1, await _host.WithDbAsync(db => db.AuditEvents.AsNoTracking().CountAsync(e => e.Action == "parties.merged")));
    }

    [Fact]
    public async Task Records_of_different_kinds_or_persons_are_not_merged()
    {
        var person = await PersonAsync(_manager, "Sample Owner");
        var company = (await _manager.PostOkAsync<SavePartyResponse>(Parties, new SavePartyRequest(PartyKind.Legal, null, null, "Sample Co", null, null, null))).Party.Id;
        var a = await PersonAsync(_manager, "Sample A");
        var b = await PersonAsync(_manager, "Sample B");
        await LinkAsync(_host, a, await StaffAccounts.CreateAsync(_host, "holder-a", null));
        await LinkAsync(_host, b, await StaffAccounts.CreateAsync(_host, "holder-b", null));

        using var kinds = await _manager.PostAsync($"{Parties}/{company}/merge", new MergePartiesRequest(person));
        using var persons = await _manager.PostAsync($"{Parties}/{a}/merge", new MergePartiesRequest(b));
        using var self = await _manager.PostAsync($"{Parties}/{a}/merge", new MergePartiesRequest(a));

        foreach (var response in new[] { kinds, persons, self })
        {
            var problem = await ApiClient.AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation.invalid_request");
            Assert.Equal("parties.merge_not_allowed", problem.GetProperty("errors")[0].GetProperty("code").GetString());
        }
    }
}
