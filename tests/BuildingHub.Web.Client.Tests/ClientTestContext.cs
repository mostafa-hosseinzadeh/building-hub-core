using System.Globalization;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Web.Client.Api;
using BuildingHub.Web.Client.Session;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;

namespace BuildingHub.Web.Client.Tests;

/// <summary>
/// A bUnit context with the client's services, in the given UI language, talking to a <see cref="FakeApi"/>. Display
/// options are the defaults (Jalali, Western digits) unless a test sets them.
/// </summary>
public abstract class ClientTestContext : BunitContext
{
    public static readonly BuildingResponse SampleBuilding =
        new("Sample Tower", null, "Asia/Tehran", 1, 1, new DateOnly(2026, 3, 21), CurrencyUnit.Irt, DigitStyle.Western, IsLive: true);

    private readonly CultureInfo _previousUiCulture = CultureInfo.CurrentUICulture;

    protected ClientTestContext(string language = "fa")
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        DisplayOptions.Current = DisplayOptions.Default with { Language = language == "en" ? InterfaceLanguage.En : InterfaceLanguage.Fa };
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddFluentUIComponents();
        Services.AddLocalization();
        Services.AddSingleton(new HttpClient(Api) { BaseAddress = new Uri("https://building.test/") });
        Services.AddSingleton<ApiClient>();
        Services.AddSingleton<SessionState>();
        Services.AddSingleton<BrowserPage>();
        Services.AddSingleton(TimeProvider.System);
        Services.AddSingleton<SupportCounts>();
    }

    protected FakeApi Api { get; } = new();

    /// <summary>Whether the signed-in user has a linked chat to approve actions in (R-0021 FR-16).</summary>
    protected bool ApprovalInBot { get; set; }

    /// <summary>The route of the sample building the signed-in user works in.</summary>
    public const string SampleRoute = "sample-tower";

    /// <summary>Signs in with the given roles, as the session endpoints would report them: the administrator on the
    /// platform, the others in the sample building, which the user has entered.</summary>
    protected Task SignInAsync(long userId = 1, params Role[] roles) => SignInAsync(SampleBuilding, userId, roles);

    /// <summary>The same in a building with blocks A and B (R-0028).</summary>
    protected Task SignInWithBlocksAsync(params Role[] roles) => SignInAsync(SampleBuilding with { Blocks = [BlockA, BlockB] }, 1, roles);

    protected static readonly BlockReference BlockA = new(1, "A");
    protected static readonly BlockReference BlockB = new(2, "B");

    private async Task SignInAsync(BuildingResponse entered, long userId, Role[] roles)
    {
        Role[] platform = [.. roles.Where(r => r == Role.Administrator)];
        Role[] building = [.. roles.Where(r => r != Role.Administrator)];
        Api.Json("GET access/session", new SessionResponse(
                true, userId, "Sample User", platform, [new SessionBuilding(1, SampleRoute, "Sample Tower", BuildingHub.Contracts.Tenancy.BuildingStatus.Active)], false, false, "csrf-token", null, false,
                ApprovalInBot: ApprovalInBot))
           .Json($"GET buildings/{SampleRoute}/access/session", new BuildingSessionResponse(SampleRoute, "Sample Tower", building, BuildingHub.Contracts.Tenancy.BuildingStatus.Active, false))
           .Json($"GET buildings/{SampleRoute}", entered);
        var session = Services.GetRequiredService<SessionState>();
        await session.LoadAsync();
        await session.EnterAsync(SampleRoute);
    }

    /// <summary>A visitor who is not signed in.</summary>
    protected async Task SignedOutAsync(bool setupRequired = false)
    {
        Api.Json("GET access/session", new SessionResponse(false, null, null, [], [], false, setupRequired, "csrf-token", null, false));
        await Services.GetRequiredService<SessionState>().LoadAsync();
    }

    /// <summary>Types into the text field with this label, as the input event would.</summary>
    protected static Task TypeAsync(IRenderedComponent<IComponent> cut, string label, string value)
    {
        var field = cut.FindComponents<Client.Components.TextField>().Single(f => f.Instance.Label == label);
        return cut.InvokeAsync(() => field.FindComponent<FluentTextInput>().Instance.ValueChanged.InvokeAsync(value));
    }

    /// <summary>Clicks the Fluent button with this exact text; the last one when several match.</summary>
    protected static Task ClickAsync(IRenderedComponent<IComponent> cut, string text)
    {
        var button = cut.FindComponents<FluentButton>().Last(b => b.Find("fluent-button").TextContent.Trim() == text);
        // bUnit parses each component's markup on its own, so the form is found from the page.
        var form = button.Instance.Type == ButtonType.Submit
            ? cut.FindAll("form").LastOrDefault(f => f.QuerySelectorAll("fluent-button").Any(b => b.TextContent.Trim() == text))
            : null;
        if (form is not null)
        {
            return form.SubmitAsync();
        }

        return cut.InvokeAsync(() => button.Instance.OnClick.InvokeAsync(new MouseEventArgs()));
    }

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _previousUiCulture;
        DisplayOptions.Current = DisplayOptions.Default;
        if (disposing)
        {
            Api.Dispose();
        }

        base.Dispose(disposing);
    }
}
