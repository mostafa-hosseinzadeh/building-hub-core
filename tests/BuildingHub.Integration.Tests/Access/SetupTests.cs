using System.Net;
using BuildingHub.Application.Tenancy;
using BuildingHub.Contracts.Building;
using BuildingHub.Domain.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingHub.Integration.Tests.Access;

/// <summary>The installation wizard and the <c>--create-admin</c> command (R-0023 FR-1).</summary>
public sealed class SetupTests(DatabaseFixture database) : IAsyncLifetime
{
    private AppHost _host = null!;

    public async ValueTask InitializeAsync() => _host = await AppHost.StartAsync(database);

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    [Trait("AC", "R-0023.AC-1")]
    public async Task The_wizard_creates_the_first_administrator_and_then_closes_for_good()
    {
        using var client = _host.CreateClient();
        Assert.True((await client.GetSessionAsync()).SetupRequired);

        var result = await client.PostOkAsync<SetupResponse>("setup", SetupData.Request());

        Assert.False((await client.GetSessionAsync()).SetupRequired);
        var (assignments, users, audit, settings) = await _host.WithDbAsync(async db => (
            await db.RoleAssignments.ToListAsync(),
            await db.Users.ToListAsync(),
            await db.AuditEvents.Select(e => new { e.Action, e.TenantId }).ToListAsync(),
            await db.PlatformSettings.SingleAsync()));
        var assignment = Assert.Single(assignments);
        Assert.Equal((result.AdministratorUserId, Role.Administrator, (long?)null), (assignment.UserId, assignment.Role, assignment.TenantId));
        Assert.Equal("+989120000001", Assert.Single(users).PhoneNumber);
        Assert.Contains(new { Action = "platform.administrator_created", TenantId = (long?)null }, audit);
        Assert.NotNull(settings.InstalledAt);
        Assert.Equal(0, await _host.WithDbAsync(db => db.Tenants.CountAsync()));

        using var again = await client.PostAsync("setup", SetupData.Request() with { Administrator = SetupData.Manager });
        await ApiClient.AssertProblemAsync(again, HttpStatusCode.NotFound, "http.not_found");
        using var page = await client.Http.GetAsync(new Uri("/setup", UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, page.StatusCode);
        Assert.Single(await _host.WithDbAsync(db => db.Users.ToListAsync()));
    }

    [Fact]
    [Trait("AC", "R-0023.AC-1")]
    public async Task A_disabled_wizard_is_not_found()
    {
        await using var host = await AppHost.StartAsync(database, new Dictionary<string, string?> { ["Setup:WizardEnabled"] = "false" });
        using var client = host.CreateClient();

        Assert.False((await client.GetSessionAsync()).SetupRequired);
        using var response = await client.PostAsync("setup", SetupData.Request());

        await ApiClient.AssertProblemAsync(response, HttpStatusCode.NotFound, "http.not_found");
        Assert.Equal(0, await host.WithDbAsync(db => db.Users.CountAsync()));
    }

    [Fact]
    public async Task Invalid_input_returns_field_errors_and_leaves_the_wizard_open()
    {
        using var client = _host.CreateClient();
        var request = SetupData.Request();
        request = request with { Administrator = request.Administrator with { UserName = "9120000001", Password = "passwordpassword" } };

        using var response = await client.PostAsync("setup", request);

        var problem = await ApiClient.AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation.invalid_request");
        var errors = problem.GetProperty("errors").EnumerateArray()
            .Select(e => (e.GetProperty("field").GetString(), e.GetProperty("code").GetString())).ToList();
        Assert.Contains(("administrator.userName", "validation.invalid_format"), errors);
        Assert.Contains(("administrator.password", "validation.password_too_common"), errors);
        Assert.Equal(0, await _host.WithDbAsync(db => db.Users.CountAsync()));
        Assert.Null((await _host.WithDbAsync(db => db.PlatformSettings.SingleAsync())).InstalledAt);
        Assert.True((await client.GetSessionAsync()).SetupRequired);
    }

    [Fact]
    public async Task The_server_command_adds_an_administrator_when_the_wizard_is_closed()
    {
        await SetupData.RunAsync(_host);
        await using var scope = _host.Factory.Services.CreateAsyncScope();
        var installation = scope.ServiceProvider.GetRequiredService<Installation>();

        var wizard = await installation.CreateAdministratorAsync(SetupData.Manager, AdministratorSource.Wizard, null, CancellationToken.None);
        var command = await installation.CreateAdministratorAsync(
            new NewAccount(null, "Second Admin", "0912 000 0099", null, "second-admin-pass-4410"), AdministratorSource.Command, null, CancellationToken.None);

        Assert.Equal("http.not_found", Assert.Single(wizard.Errors).Code);
        Assert.True(command.IsSuccess);
        var administrators = await _host.WithDbAsync(db => db.RoleAssignments.Where(a => a.Role == Role.Administrator).Select(a => a.UserId).ToListAsync());
        Assert.Contains(command.Value, administrators);
        Assert.Equal(2, administrators.Count);
    }
}
