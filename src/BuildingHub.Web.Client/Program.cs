using System.Globalization;
using BuildingHub.Contracts.Access;
using BuildingHub.Web.Client;
using BuildingHub.Web.Client.Api;
using BuildingHub.Web.Client.Session;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.FluentUI.AspNetCore.Components;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddFluentUIComponents();
builder.Services.AddLocalization();
builder.Services.AddScoped<BuildingHub.Web.Client.Theming.TeamsTheme>();
// Each call has its own timeout in ApiClient, so the HttpClient's own limit is switched off.
builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress), Timeout = Timeout.InfiniteTimeSpan });
builder.Services.AddScoped<ApiClient>();
builder.Services.AddScoped<SessionState>();
builder.Services.AddScoped<BrowserPage>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<SupportCounts>();

var host = builder.Build();

// Texts, direction, digit shapes and the calendar are chosen once here, before the first render; changing any of
// them reloads the page. "?lang=en" or "?lang=fa" switches the language of a visitor who is not signed in, and this
// browser remembers it; a signed-in user's own preference comes first (R-0018 FR-1).
var session = host.Services.GetRequiredService<SessionState>();
var browser = host.Services.GetRequiredService<BrowserPage>();
await session.LoadAsync();

// Enter the building of the address, or the user's only building, so its display defaults apply from the first
// render (ADR 0020). The layout enters it again when the address changes.
var navigation = host.Services.GetRequiredService<NavigationManager>();
var firstSegment = ClientRoutes.FirstSegment(navigation.ToBaseRelativePath(navigation.Uri));
if (session.FindBuilding(firstSegment) is { } addressed)
{
    await session.EnterAsync(addressed.Route);
}
else if (session.Buildings.Count == 1)
{
    await session.EnterAsync(session.Buildings[0].Route);
}

var query = new Uri(host.Services.GetRequiredService<NavigationManager>().Uri).Query;
InterfaceLanguage? requested = query.Contains("lang=en", StringComparison.OrdinalIgnoreCase) ? InterfaceLanguage.En
    : query.Contains("lang=fa", StringComparison.OrdinalIgnoreCase) ? InterfaceLanguage.Fa
    : null;
if (requested is { } language)
{
    await browser.SetLanguageAsync(language);
}

var display = DisplayOptions.Resolve(
    session.Session?.Preferences,
    session.Building,
    requested ?? await browser.GetLanguageAsync(),
    await browser.GetDigitsAsync());
if (session.IsAuthenticated)
{
    // The sign-in page shows these before anyone is known.
    await browser.SetLanguageAsync(display.Language);
    await browser.SetDigitsAsync(display.Digits);
}

DisplayOptions.Current = display;
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo(display.Language == InterfaceLanguage.En ? "en" : "fa");
await browser.ApplyAsync(display);

await host.RunAsync();
