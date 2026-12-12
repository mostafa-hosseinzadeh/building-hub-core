using System.Globalization;
using BuildingHub.Web.Client;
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

var host = builder.Build();

// Persian by default (R-0018). Until the per-user preference arrives in milestone 1, "?lang=en" switches the
// spike page to English; the page reloads, because texts and direction are chosen at startup.
var uri = new Uri(host.Services.GetRequiredService<NavigationManager>().Uri);
var english = uri.Query.Contains("lang=en", StringComparison.OrdinalIgnoreCase);
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo(english ? "en" : "fa");

await host.RunAsync();
