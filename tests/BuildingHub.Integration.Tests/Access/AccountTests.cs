using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.People;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static BuildingHub.Integration.Tests.People.PeopleData;
using Role = BuildingHub.Domain.Access.Role;

namespace BuildingHub.Integration.Tests.Access;

/// <summary>Accounts, invitations and reset codes (R-0003 FR-2, FR-5, FR-8 to FR-10). Synthetic data only.</summary>
public sealed class AccountTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string NewPassword = "fresh-pass-6602-q";
    private AppHost _host = null!;
    private ApiClient _admin = null!;
    private ApiClient _manager = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        await SetupData.RunAsync(_host);
        await StaffAccounts.CreateAsync(_host, "auditor", Role.Auditor);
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
    public async Task An_invited_account_gets_its_password_from_the_code_and_signs_in_with_its_phone()
    {
        var invitation = await _admin.PostOkAsync<IssuedCodeResponse>("access/users", new CreateUserRequest("Sample Helper", "0912 000 0101", null, null));

        Assert.Equal(AccessCodePurpose.Invitation, invitation.Purpose);
        var before = await _admin.GetOkAsync<UserSummary>($"access/users/{invitation.UserId}");
        Assert.False(before.HasPassword);
        Assert.Null(before.UserName);
        Assert.Equal("+989120000101", before.Phone);

        using var anonymous = _host.CreateClient();
        using (var withoutPassword = await anonymous.PostAsync("access/session/login", new LoginRequest("09120000101", NewPassword)))
        {
            await ApiClient.AssertProblemAsync(withoutPassword, HttpStatusCode.Unauthorized, "access.invalid_credentials");
        }

        using (var redeemed = await anonymous.PostAsync("access/password/redeem", new RedeemCodeRequest("+98 912 000 0101", invitation.Code, NewPassword)))
        {
            Assert.Equal(HttpStatusCode.NoContent, redeemed.StatusCode);
        }

        Assert.Equal(LoginOutcome.SignedIn, await anonymous.LoginAsync("09120000101", NewPassword));
        Assert.True((await _admin.GetOkAsync<UserSummary>($"access/users/{invitation.UserId}")).HasPassword);

        using var again = await anonymous.PostAsync("access/password/redeem", new RedeemCodeRequest("09120000101", invitation.Code, NewPassword));
        await ApiClient.AssertProblemAsync(again, HttpStatusCode.BadRequest, "access.code_invalid");
        using var invitedAgain = await _admin.PostAsync($"access/users/{invitation.UserId}/invitation", null);
        await ApiClient.AssertProblemAsync(invitedAgain, HttpStatusCode.Conflict, "access.account_already_active");
    }

    [Fact]
    public async Task The_manager_invites_a_recorded_person_whose_phone_becomes_the_account()
    {
        var person = await _manager.PostOkAsync<PersonSummary>("buildings/sample-tower/people/persons", new SavePersonRequest("Sample Tenant", "0912 000 0102", "tenant@example.org"));
        var noPhone = await PersonAsync(_manager, "Sample Without Phone");

        var invitation = await _manager.PostOkAsync<IssuedCodeResponse>($"buildings/sample-tower/people/persons/{person.Id}/invite", null);

        var linked = await _manager.GetOkAsync<PersonSummary>($"buildings/sample-tower/people/persons/{person.Id}");
        Assert.True(linked.HasAccount);
        Assert.Equal(invitation.UserId, linked.UserAccountId);
        var account = await _admin.GetOkAsync<UserSummary>($"access/users/{invitation.UserId}");
        Assert.Equal(("Sample Tenant", "+989120000102", "tenant@example.org"), (account.DisplayName, account.Phone, account.Email));

        using var twice = await _manager.PostAsync($"buildings/sample-tower/people/persons/{person.Id}/invite", null);
        await ApiClient.AssertProblemAsync(twice, HttpStatusCode.Conflict, "access.person_has_account");
        using var withoutPhone = await _manager.PostAsync($"buildings/sample-tower/people/persons/{noPhone}/invite", null);
        var problem = await ApiClient.AssertProblemAsync(withoutPhone, HttpStatusCode.BadRequest, "validation.invalid_request");
        Assert.Equal("phone", problem.GetProperty("errors")[0].GetProperty("field").GetString());
    }

    [Fact]
    [Trait("AC", "R-0003.AC-3")]
    public async Task A_reset_code_older_than_24_hours_is_refused()
    {
        var userId = await StaffAccounts.CreateAsync(_host, "resetlate", null);
        var code = await _admin.PostOkAsync<IssuedCodeResponse>($"access/users/{userId}/reset-code", null);
        Assert.Equal(AccessCodePurpose.PasswordReset, code.Purpose);

        _host.Clock.Advance(TimeSpan.FromHours(24));
        try
        {
            using var anonymous = _host.CreateClient();
            using var late = await anonymous.PostAsync("access/password/redeem", new RedeemCodeRequest("resetlate", code.Code, NewPassword));
            await ApiClient.AssertProblemAsync(late, HttpStatusCode.BadRequest, "access.reset_code_expired");
        }
        finally
        {
            _host.Clock.Advance(TimeSpan.FromHours(-24));
        }
    }

    [Fact]
    public async Task A_reset_code_sets_a_new_password_once_and_a_newer_code_replaces_it()
    {
        var userId = await StaffAccounts.CreateAsync(_host, "resetme", null);
        var first = await _admin.PostOkAsync<IssuedCodeResponse>($"access/users/{userId}/reset-code", null);
        var second = await _admin.PostOkAsync<IssuedCodeResponse>($"access/users/{userId}/reset-code", null);
        using var anonymous = _host.CreateClient();

        using var replaced = await anonymous.PostAsync("access/password/redeem", new RedeemCodeRequest("resetme", first.Code, NewPassword));
        await ApiClient.AssertProblemAsync(replaced, HttpStatusCode.BadRequest, "access.code_invalid");
        using var weak = await anonymous.PostAsync("access/password/redeem", new RedeemCodeRequest("resetme", second.Code, "short"));
        var problem = await ApiClient.AssertProblemAsync(weak, HttpStatusCode.BadRequest, "validation.invalid_request");
        Assert.Equal("newPassword", problem.GetProperty("errors")[0].GetProperty("field").GetString());
        using var wrongLogin = await anonymous.PostAsync("access/password/redeem", new RedeemCodeRequest("nobody", second.Code, NewPassword));
        await ApiClient.AssertProblemAsync(wrongLogin, HttpStatusCode.BadRequest, "access.code_invalid");

        using var redeemed = await anonymous.PostAsync("access/password/redeem", new RedeemCodeRequest("resetme", second.Code.ToLowerInvariant(), NewPassword));
        Assert.Equal(HttpStatusCode.NoContent, redeemed.StatusCode);
        Assert.Equal(LoginOutcome.SignedIn, await anonymous.LoginAsync("resetme", NewPassword));

        var actions = await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.Action.StartsWith("access.code_")).Select(e => e.Action).ToListAsync());
        Assert.Contains("access.code_issued", actions);
        Assert.Contains("access.code_failed", actions);
        Assert.Contains("access.code_redeemed", actions);
    }

    [Fact]
    public async Task Only_the_administrator_issues_reset_codes_until_step_t3()
    {
        var auditor = (await _admin.GetOkAsync<PagedList<UserSummary>>("access/users?search=auditor")).Items.Single();

        using var refused = await _manager.PostAsync($"access/users/{auditor.Id}/reset-code", null);
        await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Forbidden, "access.forbidden_role");
        var code = await _admin.PostOkAsync<IssuedCodeResponse>($"access/users/{auditor.Id}/reset-code", null);
        Assert.Matches("^[0-9A-Z]{4}-[0-9A-Z]{4}-[0-9A-Z]{4}$", code.Code);
    }

    [Fact]
    public async Task Account_administration_is_for_the_administrator()
    {
        using var auditor = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);
        foreach (var denied in new[] { _manager, auditor })
        {
            await ApiClient.AssertProblemAsync(await denied.GetAsync("access/users"), HttpStatusCode.Forbidden, "access.forbidden_role");
            using var create = await denied.PostAsync("access/users", new CreateUserRequest("Sample X", StaffAccounts.NextPhone(), null, null));
            await ApiClient.AssertProblemAsync(create, HttpStatusCode.Forbidden, "access.forbidden_role");
        }

        using var codes = await auditor.PostAsync("access/users/1/reset-code", null);
        await ApiClient.AssertProblemAsync(codes, HttpStatusCode.Forbidden, "access.forbidden_role");
    }

    [Fact]
    public async Task New_accounts_need_a_unique_phone_in_a_valid_form()
    {
        using var missing = await _admin.PostAsync("access/users", new CreateUserRequest("Sample Y", "", null, null));
        Assert.Equal("validation.required", (await ApiClient.AssertProblemAsync(missing, HttpStatusCode.BadRequest, "validation.invalid_request"))
            .GetProperty("errors")[0].GetProperty("code").GetString());
        using var taken = await _admin.PostAsync("access/users", new CreateUserRequest("Sample Y", "+98 912 000 0002", null, null));
        Assert.Equal("access.phone_taken", (await ApiClient.AssertProblemAsync(taken, HttpStatusCode.BadRequest, "validation.invalid_request"))
            .GetProperty("errors")[0].GetProperty("code").GetString());
        using var invalid = await _admin.PostAsync("access/users", new CreateUserRequest("Sample Y", "12345", null, null));
        Assert.Equal("validation.invalid_format", (await ApiClient.AssertProblemAsync(invalid, HttpStatusCode.BadRequest, "validation.invalid_request"))
            .GetProperty("errors")[0].GetProperty("code").GetString());
    }
}
