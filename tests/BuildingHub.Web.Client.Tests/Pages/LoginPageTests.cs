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
}
