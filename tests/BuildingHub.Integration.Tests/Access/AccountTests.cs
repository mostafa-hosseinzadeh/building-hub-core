using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Role = BuildingHub.Domain.Access.Role;

namespace BuildingHub.Integration.Tests.Access;

/// <summary>Accounts and reset codes (R-0003 FR-5, FR-8, FR-10, revised by ADR 0021) and the administrator's manual
/// verification of a mobile (R-0023 FR-11, ADR 0021 point 2). Synthetic data only.</summary>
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
    [Trait("Fault", "ADR-0021.9")]
    public async Task Manual_verification_creates_an_account_that_a_reset_code_opens()
    {
        var person = await _admin.PostOkAsync<VerifiedPersonResponse>("access/persons/verify", Verify("0912 000 0101", "Sample", "Helper"));

        Assert.Equal(("+989120000101", "Sample", "Helper", VerificationMethod.Manual), (person.Mobile, person.FirstName, person.LastName, person.Method));
        var before = await _admin.GetOkAsync<UserSummary>($"access/users/{person.UserId}");
        Assert.Equal(("Sample Helper", "+989120000101", false, person.Id), (before.DisplayName, before.Phone, before.HasPassword, before.PersonId));

        using var anonymous = _host.CreateClient();
        using (var withoutPassword = await anonymous.PostAsync("access/session/login", new LoginRequest("09120000101", NewPassword)))
        {
            await ApiClient.AssertProblemAsync(withoutPassword, HttpStatusCode.Unauthorized, "access.invalid_credentials");
        }

        var code = await _admin.PostOkAsync<IssuedCodeResponse>($"access/users/{person.UserId}/reset-code", null);
        using (var redeemed = await anonymous.PostAsync("access/password/redeem", new RedeemCodeRequest("+98 912 000 0101", code.Code, NewPassword)))
        {
            Assert.Equal(HttpStatusCode.NoContent, redeemed.StatusCode);
        }

        Assert.Equal(LoginOutcome.SignedIn, await anonymous.LoginAsync("09120000101", NewPassword));
        using var again = await _admin.PostAsync("access/persons/verify", Verify("0912 000 0101", "Other", "Person"));
        await ApiClient.AssertProblemAsync(again, HttpStatusCode.Conflict, "identity.mobile_already_verified");

        var audit = await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().AsNoTracking().SingleAsync(e => e.Action == "identity.verified_manually"));
        Assert.Null(audit.TenantId);
        Assert.Equal("Administrator", audit.ActingRole);
        Assert.Equal("…0101", System.Text.Json.JsonDocument.Parse(audit.Changes!).RootElement.GetProperty("mobile").GetString());
        Assert.DoesNotContain("9120000101", audit.Changes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Manual_verification_takes_the_unverified_account_holding_the_number_and_ends_its_sessions()
    {
        var managerId = await _host.WithDbAsync(db => db.Users.AsNoTracking().Where(u => u.UserName == "manager").Select(u => u.Id).SingleAsync());
        var stampBefore = await _host.WithDbAsync(db => db.Users.AsNoTracking().Where(u => u.Id == managerId).Select(u => u.SecurityStamp).SingleAsync());

        var person = await _admin.PostOkAsync<VerifiedPersonResponse>("access/persons/verify", Verify("+98 912 000 0002", "Sample", "Manager"));

        Assert.Equal(managerId, person.UserId);
        var account = await _admin.GetOkAsync<UserSummary>($"access/users/{managerId}");
        Assert.Equal((person.Id, true), (account.PersonId, account.HasPassword));
        Assert.NotEqual(stampBefore, await _host.WithDbAsync(db => db.Users.AsNoTracking().Where(u => u.Id == managerId).Select(u => u.SecurityStamp).SingleAsync()));
        using var twice = await _admin.PostAsync("access/persons/verify", new ManualVerificationRequest("0912 000 0198", "Sample", "Manager", managerId, "Checked in person."));
        await ApiClient.AssertProblemAsync(twice, HttpStatusCode.Conflict, "identity.account_already_verified");
    }

    [Fact]
    public async Task Manual_verification_checks_its_fields()
    {
        var adminId = await _host.WithDbAsync(db => db.Users.AsNoTracking().Where(u => u.UserName == "admin").Select(u => u.Id).SingleAsync());
        async Task<string?> FieldErrorAsync(ManualVerificationRequest request, string field)
        {
            using var response = await _admin.PostAsync("access/persons/verify", request);
            var problem = await ApiClient.AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation.invalid_request");
            return problem.GetProperty("errors").EnumerateArray().Where(e => e.GetProperty("field").GetString() == field)
                .Select(e => e.GetProperty("code").GetString()).FirstOrDefault();
        }

        Assert.Equal("validation.required", await FieldErrorAsync(Verify("", "Sample", "Y"), "mobile"));
        Assert.Equal("validation.invalid_format", await FieldErrorAsync(Verify("12345", "Sample", "Y"), "mobile"));
        Assert.Equal("validation.required", await FieldErrorAsync(Verify("0912 000 0111", "Sample", "Y") with { Reason = " " }, "reason"));
        Assert.Equal("validation.required", await FieldErrorAsync(Verify("0912 000 0111", "", "Y"), "firstName"));
        // The named account takes the number, which another account already has.
        Assert.Equal("access.phone_taken", await FieldErrorAsync(new ManualVerificationRequest("+98 912 000 0002", "Sample", "Admin", adminId, "Called the number."), "mobile"));
        using var unknown = await _admin.PostAsync("access/persons/verify", new ManualVerificationRequest("0912 000 0112", "Sample", "Y", 999_999, "Called."));
        await ApiClient.AssertProblemAsync(unknown, HttpStatusCode.BadRequest, "validation.invalid_request");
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
    public async Task Only_the_administrator_issues_reset_codes()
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
            using var verify = await denied.PostAsync("access/persons/verify", Verify(StaffAccounts.NextPhone(), "Sample", "X"));
            await ApiClient.AssertProblemAsync(verify, HttpStatusCode.Forbidden, "access.forbidden_role");
        }

        using var codes = await auditor.PostAsync("access/users/1/reset-code", null);
        await ApiClient.AssertProblemAsync(codes, HttpStatusCode.Forbidden, "access.forbidden_role");
    }

    private static ManualVerificationRequest Verify(string mobile, string firstName, string lastName) =>
        new(mobile, firstName, lastName, null, "Called the number and the person answered.");
}
