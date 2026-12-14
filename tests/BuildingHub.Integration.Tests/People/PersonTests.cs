using System.Net;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.People;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Integration.Tests.People;

/// <summary>People the manager records (R-0002 FR-1, NFR-1).</summary>
public sealed class PersonTests(DatabaseFixture database) : IAsyncLifetime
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
        var created = await _manager.PostOkAsync<PersonSummary>("buildings/sample-tower/people/persons", new SavePersonRequest("Sample Owner", "۰۹۱۲ ۰۰۰ ۰۰۵۵", "owner@example.org"));

        Assert.Equal("+989120000055", created.Phone);
        Assert.False(created.HasAccount);
        var audit = await _host.WithDbAsync(db => db.AuditEvents.AsNoTracking().SingleAsync(e => e.Action == "people.person_created"));
        Assert.Equal("Manager", audit.ActingRole);
        Assert.DoesNotContain("0055", audit.Changes, StringComparison.Ordinal);
        Assert.DoesNotContain("example.org", audit.Changes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_update_records_which_fields_changed()
    {
        var created = await _manager.PostOkAsync<PersonSummary>("buildings/sample-tower/people/persons", new SavePersonRequest("Sample Owner", null, null));

        var updated = await _manager.PostOkAsync<PersonSummary>($"buildings/sample-tower/people/persons/{created.Id}/update", new SavePersonRequest("Sample Owner", "09120000056", null));

        Assert.Equal("+989120000056", updated.Phone);
        var audit = await _host.WithDbAsync(db => db.AuditEvents.AsNoTracking().SingleAsync(e => e.Action == "people.person_updated"));
        Assert.Contains("\"phone\"", audit.Changes, StringComparison.Ordinal);
        Assert.DoesNotContain("0056", audit.Changes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task People_are_found_by_name_or_phone()
    {
        await _manager.PostOkAsync<PersonSummary>("buildings/sample-tower/people/persons", new SavePersonRequest("Sample Owner", "09120000057", null));
        await _manager.PostOkAsync<PersonSummary>("buildings/sample-tower/people/persons", new SavePersonRequest("Other Person", null, null));

        var byName = await _manager.GetOkAsync<PagedList<PersonSummary>>("buildings/sample-tower/people/persons?search=sample&sort=name");
        var byPhone = await _manager.GetOkAsync<PagedList<PersonSummary>>("buildings/sample-tower/people/persons?search=%2B989120000057");

        Assert.Equal("Sample Owner", Assert.Single(byName.Items).DisplayName);
        Assert.Equal("Sample Owner", Assert.Single(byPhone.Items).DisplayName);
    }

    [Fact]
    public async Task Invalid_values_are_field_errors()
    {
        using var response = await _manager.PostAsync("buildings/sample-tower/people/persons", new SavePersonRequest("", "abc", null));

        var problem = await ApiClient.AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation.invalid_request");
        Assert.Equal(2, problem.GetProperty("errors").GetArrayLength());
    }
}
