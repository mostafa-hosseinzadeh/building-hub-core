using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using Microsoft.JSInterop;

namespace BuildingHub.Web.Client.Session;

/// <summary>
/// The few things the page needs from the browser (wwwroot/js/app.js): the document's language, direction and digit
/// style (R-0018 NFR-1, ADR 0019), this browser's remembered language and digits for visitors who are not signed in,
/// focus and the clipboard. Nothing here is a secret: the session lives in an HTTP-only cookie (FE-25).
/// </summary>
public sealed class BrowserPage(IJSRuntime js)
{
    private const string LanguageKey = "buildinghub.language";
    private const string DigitsKey = "buildinghub.digits";

    /// <summary>Sets <c>lang</c> and <c>dir</c> on the html element and turns the Persian digit shapes on or off.</summary>
    public ValueTask ApplyAsync(DisplayOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var persian = options.Language == InterfaceLanguage.Fa;
        return js.InvokeVoidAsync("buildingHub.setDocument", persian ? "fa" : "en", persian ? "rtl" : "ltr", options.Digits == DigitStyle.Persian);
    }

    public async ValueTask<InterfaceLanguage?> GetLanguageAsync() =>
        Enum.TryParse<InterfaceLanguage>(await GetAsync(LanguageKey), ignoreCase: true, out var language) ? language : null;

    public ValueTask SetLanguageAsync(InterfaceLanguage language) => js.InvokeVoidAsync("buildingHub.store", LanguageKey, language.ToString());

    public async ValueTask<DigitStyle?> GetDigitsAsync() =>
        Enum.TryParse<DigitStyle>(await GetAsync(DigitsKey), ignoreCase: true, out var digits) ? digits : null;

    public ValueTask SetDigitsAsync(DigitStyle digits) => js.InvokeVoidAsync("buildingHub.store", DigitsKey, digits.ToString());

    /// <summary>Moves focus to the element with <paramref name="id"/>, if there is one (FE-18).</summary>
    public ValueTask FocusAsync(string id) => js.InvokeVoidAsync("buildingHub.focus", id);

    /// <summary>Copies <paramref name="text"/>; false when the browser refused.</summary>
    public ValueTask<bool> CopyAsync(string text) => js.InvokeAsync<bool>("buildingHub.copy", text);

    /// <summary>Opens the browser's print dialog, for recovery codes.</summary>
    public ValueTask PrintAsync() => js.InvokeVoidAsync("print");

    /// <summary>Asks the user to confirm with the browser's own dialog.</summary>
    public ValueTask<bool> ConfirmAsync(string message) => js.InvokeAsync<bool>("confirm", message);

    /// <summary>The fragment of the address without the <c>#</c>, where links carry their secrets (password reset).</summary>
    public ValueTask<string> GetFragmentAsync() => js.InvokeAsync<string>("buildingHub.fragment");

    private async ValueTask<string?> GetAsync(string key)
    {
        try
        {
            return await js.InvokeAsync<string?>("buildingHub.read", key);
        }
        catch (JSException)
        {
            // Storage switched off in this browser: nothing remembered.
            return null;
        }
    }
}
