using System.Net;
using BuildingHub.Contracts.Building;
using BuildingHub.Domain.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Integration.Tests.Access;

/// <summary>The setup wizard (R-0001 FR-1, FR-4).</summary>
public sealed class SetupTests(DatabaseFixture database) : IAsyncLifetime
{
    private AppHost _host = null!;

    public async ValueTask InitializeAsync() => _host = await AppHost.StartAsync(database);

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Setup_creates_the_building_the_administrator_and_the_first_manager_term()
    {
        using var client = _host.CreateClient();
        Assert.True((await client.GetSessionAsync()).SetupRequired);

        var result = await client.PostOkAsync<SetupResponse>("building/setup", SetupData.Request());

        Assert.False((await client.GetSessionAsync()).SetupRequired);
        var (assignments, terms, users, audit) = await _host.WithDbAsync(async db => (
            await db.RoleAssignments.ToListAsync(),
            await db.ManagementTerms.ToListAsync(),
            await db.Users.OrderBy(u => u.Id).ToListAsync(),
            await db.AuditEvents.Select(e => e.Action).ToListAsync()));
        var assignment = Assert.Single(assignments);
        Assert.Equal((result.AdministratorUserId, Role.Administrator), (assignment.UserId, assignment.Role));
        var term = Assert.Single(terms);
        Assert.Equal(result.ManagerUserId, term.UserId);
        Assert.Null(term.EndedAt);
        Assert.Equal(["admin", "manager"], users.Select(u => u.UserName));
        Assert.Equal(["+989120000001", "+989120000002"], users.Select(u => u.PhoneNumber));
        Assert.Contains("building.setup", audit);
    }

    [Fact]
    public async Task The_administrator_can_be_the_first_manager()
    {
        var result = await SetupData.RunAsync(_host, administratorIsManager: true);

        Assert.Equal(result.AdministratorUserId, result.ManagerUserId);
    }

    [Fact]
    [Trait("AC", "R-0001.AC-1")]
    public async Task A_second_building_is_refused()
    {
        await SetupData.RunAsync(_host);
        using var client = _host.CreateClient();

        var second = await client.PostAsync("building/setup", SetupData.Request() with { SetupCode = "anything" });

        await ApiClient.AssertProblemAsync(second, HttpStatusCode.Conflict, "building.already_exists");
        Assert.Equal(1, await _host.WithDbAsync(db => db.Buildings.CountAsync()));
    }

    [Fact]
    public async Task A_wrong_setup_code_is_refused()
    {
        using var client = _host.CreateClient();

        var response = await client.PostAsync("building/setup", SetupData.Request() with { SetupCode = "WRONGCODE000" });

        await ApiClient.AssertProblemAsync(response, HttpStatusCode.Forbidden, "access.setup_code_invalid");
        Assert.True((await client.GetSessionAsync()).SetupRequired);
    }

    [Fact]
    public async Task Invalid_input_returns_field_errors_and_creates_nothing()
    {
        using var client = _host.CreateClient();
        var request = SetupData.Request();
        request = request with
        {
            Building = request.Building with { Name = " ", TimeZone = "Mars/Olympus" },
            Administrator = request.Administrator with { UserName = "9120000001", Password = "short" },
            Manager = request.Manager! with { Password = "passwordpassword" },
        };

        var response = await client.PostAsync("building/setup", request);

        var problem = await ApiClient.AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation.invalid_request");
        var errors = problem.GetProperty("errors").EnumerateArray()
            .Select(e => (e.GetProperty("field").GetString(), e.GetProperty("code").GetString())).ToList();
        Assert.Contains(("building.name", "validation.required"), errors);
        Assert.Contains(("building.timeZone", "validation.invalid_time_zone"), errors);
        Assert.Equal(0, await _host.WithDbAsync(db => db.Users.CountAsync()));
    }

    [Fact]
    public async Task Account_errors_are_reported_per_account()
    {
        using var client = _host.CreateClient();
        var request = SetupData.Request();
        request = request with { Administrator = request.Administrator with { UserName = "9120000001", Password = "passwordpassword" } };

        var response = await client.PostAsync("building/setup", request);

        var problem = await ApiClient.AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation.invalid_request");
        var errors = problem.GetProperty("errors").EnumerateArray()
            .Select(e => (e.GetProperty("field").GetString(), e.GetProperty("code").GetString())).ToList();
        Assert.Contains(("administrator.userName", "validation.invalid_format"), errors);
        Assert.Contains(("administrator.password", "validation.password_too_common"), errors);
    }

    [Fact]
    public async Task A_failure_after_the_first_account_rolls_back_everything()
    {
        using var client = _host.CreateClient();
        var request = SetupData.Request();
        request = request with { Manager = request.Manager! with { Phone = "09120000001" } };

        var response = await client.PostAsync("building/setup", request);

        var problem = await ApiClient.AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation.invalid_request");
        Assert.Equal("manager.phone", problem.GetProperty("errors")[0].GetProperty("field").GetString());
        Assert.Equal(0, await _host.WithDbAsync(db => db.Buildings.CountAsync()));
        Assert.Equal(0, await _host.WithDbAsync(db => db.Users.CountAsync()));
    }
}
