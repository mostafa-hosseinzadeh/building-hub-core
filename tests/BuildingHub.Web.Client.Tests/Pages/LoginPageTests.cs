using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Errors;
using BuildingHub.Web.Client.Features.Access;
using Bunit;
using Microsoft.AspNetCore.Components;

namespace BuildingHub.Web.Client.Tests.Pages;

/// <summary>Sign-in with password and TOTP (R-0003 FR-1, FR-3; prototypes/m1/login.html).</summary>
public sealed class LoginPageTests() : ClientTestContext("en")
{
    [Fact]
    public async Task Empty_fields_are_marked_and_nothing_is_sent()
    {
        await SignedOutAsync();
        var page = Render<LoginPage>();

        await ClickAsync(page, "Sign-in");

        Assert.Equal(2, page.Markup.Split("Required.").Length - 1);
        Assert.Empty(Api.Posts("access/session/login"));
    }

    [Fact]
    public async Task Wrong_credentials_show_the_message_and_keep_the_login_name()
    {
        await SignedOutAsync();
        Api.Problem("POST access/session/login", HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
        var page = Render<LoginPage>();

        await TypeAsync(page, "Phone number or user name", "09120000001");
        await TypeAsync(page, "Password", "a wrong password");
        await ClickAsync(page, "Sign-in");

        Assert.Contains("The phone number, user name or password is wrong.", page.Find("[role=alert]").TextContent, StringComparison.Ordinal);
        Assert.Contains("09120000001", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_second_click_while_signing_in_sends_nothing_more()
    {
        await SignedOutAsync();
        var answer = new TaskCompletionSource<HttpResponseMessage>();
        Api.OnAsync("POST access/session/login", _ => answer.Task);
        var page = Render<LoginPage>();
        await TypeAsync(page, "Phone number or user name", "09120000001");
        await TypeAsync(page, "Password", "a long password");

        var first = ClickAsync(page, "Sign-in");
        var second = ClickAsync(page, "Sign-in");
        answer.SetResult(FakeApi.Respond(new LoginResponse(LoginOutcome.TotpRequired)));
        await Task.WhenAll(first, second);

        Assert.Single(Api.Posts("access/session/login"));
    }

    [Fact]
    public async Task The_totp_step_follows_a_right_password_and_then_signs_in()
    {
        await SignedOutAsync();
        Api.Json("POST access/session/login", new LoginResponse(LoginOutcome.TotpRequired))
           .Json("POST access/session/totp", new LoginResponse(LoginOutcome.SignedIn));
        var page = Render<LoginPage>();
        await TypeAsync(page, "Phone number or user name", "09120000001");
        await TypeAsync(page, "Password", "a long password");
        await ClickAsync(page, "Sign-in");

        await TypeAsync(page, "Code", "123456");
        await ClickAsync(page, "Verify");

        Assert.Contains("\"code\":\"123456\"", Assert.Single(Api.Posts("access/session/totp")).Body, StringComparison.Ordinal);
        var navigation = Services.GetService<NavigationManager>()!;
        Assert.Equal(navigation.BaseUri, navigation.Uri);
    }

    [Fact]
    [Trait("AC", "R-0021.AC-13")]
    public async Task A_sign_in_approved_in_the_bot_continues_by_itself()
    {
        var answer = new TaskCompletionSource<HttpResponseMessage>();
        Api.Json("POST access/session/approvals", new ApprovalResponse(7, ApprovalState.Waiting, DateTimeOffset.UtcNow.AddMinutes(5), 47))
           .OnAsync("GET access/session/approvals/7", _ => answer.Task)
           .Json("POST access/session/approvals/7/complete", new LoginResponse(LoginOutcome.SignedIn));
        var page = await AtCodeAsync(approvalInBot: true);

        var asking = ClickAsync(page, "Approve in the bot");
        page.WaitForAssertion(() => Assert.Equal("47", page.Find(".approval-number").TextContent.Trim()));
        Assert.Empty(Api.Posts("access/session/approvals/7/complete"));
        answer.SetResult(FakeApi.Respond(new ApprovalResponse(7, ApprovalState.Approved, DateTimeOffset.UtcNow.AddMinutes(5), 47)));
        await asking;

        Assert.Single(Api.Posts("access/session/approvals/7/complete"));
        Assert.Empty(Api.Posts("access/session/totp"));
    }

    [Fact]
    [Trait("AC", "R-0021.AC-13")]
    public async Task A_sign_in_rejected_in_the_bot_starts_again_with_the_password()
    {
        Api.Json("POST access/session/approvals", new ApprovalResponse(7, ApprovalState.Waiting, DateTimeOffset.UtcNow.AddMinutes(5), 47))
           .Json("GET access/session/approvals/7", new ApprovalResponse(7, ApprovalState.Rejected, DateTimeOffset.UtcNow.AddMinutes(5), 47));
        var page = await AtCodeAsync(approvalInBot: true);

        await ClickAsync(page, "Approve in the bot");

        Assert.Contains("The sign-in was rejected in the bot", page.Find("[role=alert]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Password", page.Markup, StringComparison.Ordinal);
        Assert.Empty(Api.Posts("access/session/approvals/7/complete"));
    }

    [Fact]
    [Trait("AC", "R-0021.AC-12")]
    [Trait("AC", "R-0021.AC-14")]
    public async Task Only_the_code_is_offered_when_the_bot_cannot_approve()
    {
        Assert.DoesNotContain("Approve in the bot", (await AtCodeAsync(approvalInBot: false)).Markup, StringComparison.Ordinal);

        // After a sign-in link from the bot.
        var navigation = Services.GetService<NavigationManager>()!;
        navigation.NavigateTo("login?step=totp");
        var linked = Render<LoginPage>();
        Assert.Contains("Two-step verification code", linked.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Approve in the bot", linked.Markup, StringComparison.Ordinal);
    }

    private async Task<IRenderedComponent<LoginPage>> AtCodeAsync(bool approvalInBot)
    {
        await SignedOutAsync();
        Api.Json("POST access/session/login", new LoginResponse(LoginOutcome.TotpRequired, approvalInBot));
        var page = Render<LoginPage>();
        await TypeAsync(page, "Phone number or user name", "09120000001");
        await TypeAsync(page, "Password", "a long password");
        await ClickAsync(page, "Sign-in");
        return page;
    }
}
