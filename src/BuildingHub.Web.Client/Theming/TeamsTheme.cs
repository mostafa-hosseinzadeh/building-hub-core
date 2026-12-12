using Microsoft.JSInterop;

namespace BuildingHub.Web.Client.Theming;

/// <summary>
/// Applies the Fluent UI Teams theme in light, dark or system mode. Fluent UI Blazor 5.1.0's
/// <c>IThemeService.SetThemeAsync(ThemeColorVariant.Teams, mode)</c> calls a script function that its own script
/// does not define (<c>setTeamsThemeMode</c>), so this calls the functions the script does define. Fluent UI stores
/// the choice in this browser only. Replace with <c>IThemeService</c> when the package is fixed.
/// </summary>
public sealed class TeamsTheme(IJSRuntime js)
{
    /// <summary>Applies the Teams theme, keeping the mode stored in this browser (the system setting by default).</summary>
    public async Task ApplyAsync() => await js.InvokeVoidAsync("Blazor.theme.setTeamsTheme");

    /// <summary>Whether the theme now shown is dark.</summary>
    public async Task<bool> IsDarkAsync() => await js.InvokeAsync<bool>("Blazor.theme.isDarkMode");

    /// <summary>Shows the light or dark Teams theme and remembers the choice in this browser.</summary>
    public async Task SetDarkAsync(bool dark) => await js.InvokeVoidAsync("Blazor.theme.setThemeMode", dark ? "dark" : "light");
}
