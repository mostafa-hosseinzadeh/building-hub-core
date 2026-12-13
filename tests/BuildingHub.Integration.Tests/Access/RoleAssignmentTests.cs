using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Integration.Tests.Access;

/// <summary>Role assignment by the administrator (R-0004 FR-1 to FR-3). Synthetic data only.</summary>
public sealed class RoleAssignmentTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateOnly From = new(2026, 3, 21);
    private AppHost _host = null!;
    private ApiClient _admin = null!;
    private SetupResponseIds _ids = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(postgres);
        var setup = await SetupData.RunAsync(_host);
        _ids = new SetupResponseIds(setup.AdministratorUserId, setup.ManagerUserId);
        _admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    [Trait("AC", "R-0004.AC-4")]
    public async Task The_manager_role_is_refused_while_a_manager_is_active()
    {
        var userId = await StaffAccounts.CreateAsync(_host, "hopeful", null);

        using var refused = await _admin.PostAsync("access/role-assignments", new AssignRoleRequest(userId, Role.Manager, From, null));

        await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Conflict, "access.use_handover");
    }

    [Fact]
    public async Task An_assigned_auditor_holds_the_role_at_the_next_sign_in()
    {
        var userId = await StaffAccounts.CreateAsync(_host, "newauditor", null);

        var assigned = await _admin.PostOkAsync<RoleAssignmentItem>("access/role-assignments", new AssignRoleRequest(userId, Role.Auditor, From, null));

        Assert.Equal((userId, Role.Auditor, From, (DateOnly?)null), (assigned.UserId, assigned.Role, assigned.FromDate, assigned.ToDate));
        using var auditor = await StaffAccounts.SignInAsync(_host, "newauditor", StaffAccounts.Password);
        Assert.Contains(Role.Auditor, (await auditor.GetSessionAsync()).Roles);
        Assert.Contains(assigned, await _admin.GetOkAsync<List<RoleAssignmentItem>>($"access/role-assignments?userId={userId}"));
        var audit = await _host.WithDbAsync(db => db.AuditEvents.AsNoTracking().SingleAsync(e => e.Action == "access.role_assigned"));
        Assert.Equal("Administrator", audit.ActingRole);

        using var overlapping = await _admin.PostAsync("access/role-assignments", new AssignRoleRequest(userId, Role.Auditor, From.AddDays(10), null));
        await ApiClient.AssertProblemAsync(overlapping, HttpStatusCode.Conflict, "access.role_already_assigned");

        var ended = await _admin.PostOkAsync<RoleAssignmentItem>($"access/role-assignments/{assigned.Id}/end", new EndRoleAssignmentRequest(From));
        Assert.Equal(From, ended.ToDate);
        Assert.DoesNotContain(Role.Auditor, (await _admin.GetOkAsync<UserSummary>($"access/users/{userId}")).Roles);
    }

    [Fact]
    public async Task Roles_from_terms_and_tenures_are_not_assigned()
    {
        foreach (var role in new[] { Role.Owner, Role.Resident, Role.PastManager, Role.IncomingManager })
        {
            using var refused = await _admin.PostAsync("access/role-assignments", new AssignRoleRequest(_ids.Manager, role, From, null));
            var problem = await ApiClient.AssertProblemAsync(refused, HttpStatusCode.BadRequest, "validation.invalid_request");
            Assert.Equal("access.role_not_assignable", problem.GetProperty("errors")[0].GetProperty("code").GetString());
        }

        using var unknownUser = await _admin.PostAsync("access/role-assignments", new AssignRoleRequest(999_999, Role.Auditor, From, null));
        Assert.Equal("userId", (await ApiClient.AssertProblemAsync(unknownUser, HttpStatusCode.BadRequest, "validation.invalid_request"))
            .GetProperty("errors")[0].GetProperty("field").GetString());
    }

    [Fact]
    public async Task The_last_administrator_assignment_is_not_ended()
    {
        var assignment = (await _admin.GetOkAsync<List<RoleAssignmentItem>>($"access/role-assignments?userId={_ids.Administrator}")).Single();

        using var refused = await _admin.PostAsync($"access/role-assignments/{assignment.Id}/end", new EndRoleAssignmentRequest(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30)));

        await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Conflict, "access.last_administrator");
    }

    [Fact]
    public async Task Only_the_administrator_assigns_roles()
    {
        using var manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);

        await ApiClient.AssertProblemAsync(await manager.GetAsync("access/role-assignments"), HttpStatusCode.Forbidden, "access.forbidden_role");
        using var refused = await manager.PostAsync("access/role-assignments", new AssignRoleRequest(_ids.Manager, Role.Auditor, From, null));
        await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Forbidden, "access.forbidden_role");
    }

    private sealed record SetupResponseIds(long Administrator, long Manager);
}
