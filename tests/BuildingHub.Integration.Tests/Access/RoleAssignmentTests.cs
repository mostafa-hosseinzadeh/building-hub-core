using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Integration.Tests.Access;

/// <summary>Role assignment (R-0004 FR-1 to FR-3; ADR 0020): administrators on the platform by an administrator,
/// auditors in a building by its manager. Synthetic data only.</summary>
public sealed class RoleAssignmentTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Building = "buildings/sample-tower/access/role-assignments";
    private const string Platform = "access/role-assignments";
    private static readonly DateOnly From = new(2026, 3, 21);
    private AppHost _host = null!;
    private ApiClient _admin = null!;
    private ApiClient _manager = null!;
    private SetupResponseIds _ids = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        var setup = await SetupData.RunAsync(_host);
        _ids = new SetupResponseIds(setup.AdministratorUserId, setup.ManagerUserId);
        _admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        _manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _manager.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    [Trait("AC", "R-0004.AC-4")]
    public async Task The_manager_role_is_refused_while_a_manager_is_active()
    {
        var userId = await StaffAccounts.CreateAsync(_host, "hopeful", null);

        using var refused = await _manager.PostAsync(Building, new AssignRoleRequest(userId, Role.Manager, From, null));

        await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Conflict, "access.use_handover");
    }

    [Fact]
    public async Task The_manager_assigns_an_auditor_who_holds_the_role_in_the_building_only()
    {
        var userId = await StaffAccounts.CreateAsync(_host, "newauditor", null);

        var assigned = await _manager.PostOkAsync<RoleAssignmentItem>(Building, new AssignRoleRequest(userId, Role.Auditor, From, null));

        Assert.Equal((userId, Role.Auditor, From, (DateOnly?)null), (assigned.UserId, assigned.Role, assigned.FromDate, assigned.ToDate));
        using var auditor = await StaffAccounts.SignInAsync(_host, "newauditor", StaffAccounts.Password);
        var session = await auditor.GetSessionAsync();
        Assert.DoesNotContain(Role.Auditor, session.Roles);
        Assert.Equal(SetupData.Route, Assert.Single(session.Buildings).Route);
        Assert.Contains(Role.Auditor, (await auditor.GetOkAsync<BuildingSessionResponse>("buildings/sample-tower/access/session")).Roles);
        Assert.Contains(assigned, await _manager.GetOkAsync<List<RoleAssignmentItem>>($"{Building}?userId={userId}"));
        Assert.Empty(await _admin.GetOkAsync<List<RoleAssignmentItem>>($"{Platform}?userId={userId}"));
        var audit = await _host.WithDbAsync(db => db.AuditEvents.AsNoTracking().SingleAsync(e => e.Action == "access.role_assigned"));
        Assert.Equal("Manager", audit.ActingRole);

        using var overlapping = await _manager.PostAsync(Building, new AssignRoleRequest(userId, Role.Auditor, From.AddDays(10), null));
        await ApiClient.AssertProblemAsync(overlapping, HttpStatusCode.Conflict, "access.role_already_assigned");

        var ended = await _manager.PostOkAsync<RoleAssignmentItem>($"{Building}/{assigned.Id}/end", new EndRoleAssignmentRequest(From));
        Assert.Equal(From, ended.ToDate);
        await ApiClient.AssertProblemAsync(await auditor.GetAsync("buildings/sample-tower"), HttpStatusCode.NotFound, "tenancy.building_not_found");
    }

    [Fact]
    public async Task Each_place_assigns_only_its_own_role()
    {
        using var auditorOnPlatform = await _admin.PostAsync(Platform, new AssignRoleRequest(_ids.Manager, Role.Auditor, From, null));
        using var administratorInBuilding = await _manager.PostAsync(Building, new AssignRoleRequest(_ids.Manager, Role.Administrator, From, null));

        foreach (var refused in new[] { auditorOnPlatform, administratorInBuilding })
        {
            var problem = await ApiClient.AssertProblemAsync(refused, HttpStatusCode.BadRequest, "validation.invalid_request");
            Assert.Equal("access.role_not_assignable", problem.GetProperty("errors")[0].GetProperty("code").GetString());
        }

        var administrator = (await _admin.GetOkAsync<List<RoleAssignmentItem>>($"{Platform}?userId={_ids.Administrator}")).Single();
        using var endedElsewhere = await _manager.PostAsync($"{Building}/{administrator.Id}/end", new EndRoleAssignmentRequest(From));
        await ApiClient.AssertProblemAsync(endedElsewhere, HttpStatusCode.NotFound, "http.not_found");
    }

    [Fact]
    public async Task Roles_from_terms_and_tenures_are_not_assigned()
    {
        foreach (var role in new[] { Role.Owner, Role.Resident, Role.PastManager, Role.IncomingManager })
        {
            using var refused = await _manager.PostAsync(Building, new AssignRoleRequest(_ids.Manager, role, From, null));
            var problem = await ApiClient.AssertProblemAsync(refused, HttpStatusCode.BadRequest, "validation.invalid_request");
            Assert.Equal("access.role_not_assignable", problem.GetProperty("errors")[0].GetProperty("code").GetString());
        }

        using var unknownUser = await _admin.PostAsync(Platform, new AssignRoleRequest(999_999, Role.Administrator, From, null));
        Assert.Equal("userId", (await ApiClient.AssertProblemAsync(unknownUser, HttpStatusCode.BadRequest, "validation.invalid_request"))
            .GetProperty("errors")[0].GetProperty("field").GetString());
    }

    [Fact]
    public async Task The_last_administrator_assignment_is_not_ended()
    {
        var assignment = (await _admin.GetOkAsync<List<RoleAssignmentItem>>($"{Platform}?userId={_ids.Administrator}")).Single();

        using var refused = await _admin.PostAsync($"{Platform}/{assignment.Id}/end", new EndRoleAssignmentRequest(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30)));

        await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Conflict, "access.last_administrator");
    }

    [Fact]
    public async Task Only_the_administrator_and_the_buildings_manager_assign_roles()
    {
        await StaffAccounts.CreateAsync(_host, "auditor", Domain.Access.Role.Auditor);
        using var auditor = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);

        await ApiClient.AssertProblemAsync(await _manager.GetAsync(Platform), HttpStatusCode.Forbidden, "access.forbidden_role");
        using var managerOnPlatform = await _manager.PostAsync(Platform, new AssignRoleRequest(_ids.Manager, Role.Administrator, From, null));
        await ApiClient.AssertProblemAsync(managerOnPlatform, HttpStatusCode.Forbidden, "access.forbidden_role");
        using var auditorInBuilding = await auditor.PostAsync(Building, new AssignRoleRequest(_ids.Manager, Role.Auditor, From, null));
        await ApiClient.AssertProblemAsync(auditorInBuilding, HttpStatusCode.Forbidden, "access.forbidden_role");
        using var adminInBuilding = await _admin.PostAsync(Building, new AssignRoleRequest(_ids.Manager, Role.Auditor, From, null));
        await ApiClient.AssertProblemAsync(adminInBuilding, HttpStatusCode.Forbidden, "tenancy.building_read_only");
    }

    private sealed record SetupResponseIds(long Administrator, long Manager);
}
