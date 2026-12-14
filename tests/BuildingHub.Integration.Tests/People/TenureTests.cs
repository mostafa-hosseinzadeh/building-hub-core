using System.Data.Common;
using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.People;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static BuildingHub.Integration.Tests.People.PeopleData;

namespace BuildingHub.Integration.Tests.People;

/// <summary>Ownership and residency tenures (R-0002 FR-2 to FR-4, FR-8) and the roles they give (R-0004 FR-5).</summary>
public sealed class TenureTests(DatabaseFixture database) : IAsyncLifetime
{
    private AppHost _host = null!;
    private ApiClient _manager = null!;
    private long _apartment5;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        await SetupData.RunAsync(_host);
        _apartment5 = await ApartmentAsync(_host, "5");
        _manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
    }

    public async ValueTask DisposeAsync()
    {
        _manager.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    [Trait("AC", "R-0002.AC-1")]
    public async Task Co_owner_shares_that_do_not_total_100_are_refused()
    {
        var a = await PersonAsync(_manager, "Sample Owner A");
        var b = await PersonAsync(_manager, "Sample Owner B");

        using var response = await _manager.PostAsync("buildings/sample-tower/people/tenures", Ownership(_apartment5, Farvardin1403, new(a, 50m), new(b, 40m)));

        await ApiClient.AssertProblemAsync(response, HttpStatusCode.BadRequest, "people.coowner_shares_not_100");
        Assert.Equal(0, await _host.WithDbAsync(db => db.Tenures.CountAsync()));
    }

    [Fact]
    [Trait("AC", "R-0002.AC-2")]
    public async Task An_overlapping_residency_is_refused_until_the_first_one_ends()
    {
        var first = await CreateAsync(Residency(_apartment5, Farvardin1403));

        using var refused = await _manager.PostAsync("buildings/sample-tower/people/tenures", Residency(_apartment5, Farvardin1404));
        await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Conflict, "people.tenure_overlap");

        var ended = await _manager.PostOkAsync<TenureSummary>($"buildings/sample-tower/people/tenures/{first.Id}/end", new EndTenureRequest(LastOf1403));
        Assert.Equal(LastOf1403, ended.ToDate);

        var second = await CreateAsync(Residency(_apartment5, Farvardin1404));
        Assert.Null(second.ToDate);

        // Moving the second residency back into the first is refused as well.
        using var moved = await _manager.PostAsync($"buildings/sample-tower/people/tenures/{second.Id}/update", new UpdateTenureRequest(LastOf1403, null, null, null));
        await ApiClient.AssertProblemAsync(moved, HttpStatusCode.Conflict, "people.tenure_overlap");

        var audit = await _host.WithDbAsync(db => db.AuditEvents.AsNoTracking().SingleAsync(e => e.Action == "people.tenure_ended"));
        Assert.Equal("Manager", audit.ActingRole);
    }

    [Fact]
    public async Task An_ownership_and_a_residency_may_run_at_the_same_time()
    {
        var owner = await PersonAsync(_manager, "Sample Owner");
        await CreateAsync(Ownership(_apartment5, Farvardin1403, new CoOwnerShare(owner, 100m)));

        var residency = await CreateAsync(Residency(_apartment5, Farvardin1403));

        Assert.Equal(TenureKind.Residency, residency.Kind);
    }

    [Fact]
    public async Task The_database_refuses_overlapping_tenures_written_directly()
    {
        await CreateAsync(Residency(_apartment5, Farvardin1403));

        var error = await Assert.ThrowsAnyAsync<DbException>(() => _host.WithDbAsync(db => db.Database.ExecuteSqlAsync($"""
            INSERT INTO "People"."Tenure" ("TenantId", "ApartmentId", "Kind", "FromDate", "CreatedAt")
            VALUES ((SELECT "Id" FROM "Tenancy"."Tenant"), {_apartment5}, 'Residency', {Farvardin1404}, {DateTimeOffset.UtcNow})
            """)));

        DatabaseErrors.AssertOverlap(error, "EX_Tenure_NoOverlap");
    }

    [Fact]
    public async Task An_owner_occupied_apartment_gets_an_ownership_and_a_residency()
    {
        var a = await PersonAsync(_manager, "Sample Owner A");
        var b = await PersonAsync(_manager, "Sample Owner B");

        using var response = await _manager.PostAsync("buildings/sample-tower/people/tenures", Ownership(_apartment5, Farvardin1403, new(a, 40m), new(b, 60m)) with { OwnerOccupied = true });
        Assert.True(response.IsSuccessStatusCode);
        var created = (await System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<CreateTenureResponse>(response.Content, TestContext.Current.CancellationToken))!;

        Assert.Equal([TenureKind.Ownership, TenureKind.Residency], created.Tenures.Select(t => t.Kind));
        Assert.Equal([b, a], created.Tenures[0].CoOwners.Select(c => c.PersonId));
        Assert.Equal(b, created.Tenures[1].ContactPersonId);
        Assert.Equal("Sample Owner B", created.Tenures[1].ContactPersonName);
    }

    [Fact]
    [Trait("AC", "R-0002.AC-4")]
    public async Task A_residency_without_a_contact_names_only_its_apartment()
    {
        var created = await CreateAsync(Residency(_apartment5, Farvardin1403));

        var read = await _manager.GetOkAsync<TenureSummary>($"buildings/sample-tower/people/tenures/{created.Id}");

        Assert.Null(read.ContactPersonId);
        Assert.Null(read.ContactPersonName);
        Assert.Equal("5", read.ApartmentNumber);
        Assert.Empty(read.CoOwners);
    }

    [Fact]
    public async Task Unknown_apartments_and_people_are_field_errors()
    {
        using var response = await _manager.PostAsync("buildings/sample-tower/people/tenures", Ownership(999_999, Farvardin1403, new CoOwnerShare(888_888, 100m)));

        var problem = await ApiClient.AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation.invalid_request");
        var fields = problem.GetProperty("errors").EnumerateArray().Select(e => (e.GetProperty("field").GetString(), e.GetProperty("code").GetString()));
        Assert.Equal([("apartmentId", "validation.unknown_reference"), ("coOwners[0].personId", "validation.unknown_reference")], fields);
    }

    [Fact]
    public async Task Tenures_are_listed_by_apartment_person_and_active_date()
    {
        var contact = await PersonAsync(_manager, "Sample Resident");
        await CreateAsync(Residency(_apartment5, Farvardin1403, LastOf1403, contact));
        await CreateAsync(Residency(_apartment5, Farvardin1404));

        var forPerson = await _manager.GetOkAsync<PagedList<TenureSummary>>($"buildings/sample-tower/people/tenures?personId={contact}");
        var activeIn1404 = await _manager.GetOkAsync<PagedList<TenureSummary>>($"buildings/sample-tower/people/tenures?apartmentId={_apartment5}&activeOn={Farvardin1404:yyyy-MM-dd}");

        Assert.Equal(contact, Assert.Single(forPerson.Items).ContactPersonId);
        Assert.Equal(Farvardin1404, Assert.Single(activeIn1404.Items).FromDate);
    }

    [Fact]
    public async Task A_linked_account_gets_the_owner_and_resident_roles_of_its_tenures_from_their_first_day()
    {
        var userId = await StaffAccounts.CreateAsync(_host, "resident", null);
        var person = await PersonAsync(_manager, "Sample Resident");
        await _host.WithDbAsync(async db =>
        {
            (await db.Persons.SingleAsync(p => p.Id == person)).LinkAccount(userId);
            return await db.SaveChangesAsync();
        });
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await CreateAsync(Residency(_apartment5, today.AddDays(-30), today.AddDays(-1), person));
        await CreateAsync(Ownership(_apartment5, today.AddDays(30), new CoOwnerShare(person, 100m)));

        using var client = await StaffAccounts.SignInAsync(_host, "resident", StaffAccounts.Password);
        var session = await client.GetOkAsync<BuildingSessionResponse>("buildings/sample-tower/access/session");

        // The residency has ended and still gives the role (R-0004 FR-5); the ownership has not started yet.
        Assert.Equal([Role.Resident], session.Roles);
    }

    private async Task<TenureSummary> CreateAsync(CreateTenureRequest request) =>
        Assert.Single((await _manager.PostOkAsync<CreateTenureResponse>("buildings/sample-tower/people/tenures", request)).Tenures);
}
