using BuildingHub.Web.Client.Components;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;

namespace BuildingHub.Web.Client.Tests;

/// <summary>Tests of pages with forms, in English: fills the fields by their labels.</summary>
public abstract class FormTestContext() : ClientTestContext("en")
{
    protected string Uri => Services.GetRequiredService<NavigationManager>().Uri;

    protected void Open(string address) => Services.GetRequiredService<NavigationManager>().NavigateTo(address);

    protected static Task TypeAreaAsync(IRenderedComponent<IComponent> cut, string label, string value)
    {
        var field = cut.FindComponents<TextAreaField>().Last(f => f.Instance.Label == label);
        return cut.InvokeAsync(() => field.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync(value));
    }

    /// <summary>Chooses in the drop-down with this label; <paramref name="index"/> when a form has several.</summary>
    protected static Task ChooseAsync<T>(IRenderedComponent<IComponent> cut, string label, Func<T, bool> choice, int index = 0)
    {
        var field = cut.FindComponents<ChoiceField<T>>().Where(f => f.Instance.Label == label).ElementAt(index);
        return cut.InvokeAsync(() => field.Instance.ValueChanged.InvokeAsync(field.Instance.Items.Single(choice)));
    }

    protected static Task DateAsync(IRenderedComponent<IComponent> cut, string label, DateOnly? value)
    {
        var field = cut.FindComponents<DateField>().Single(f => f.Instance.Label == label);
        return cut.InvokeAsync(() => field.Instance.ValueChanged.InvokeAsync(value));
    }

    protected static Task AmountAsync(IRenderedComponent<IComponent> cut, string label, string value, int index = 0)
    {
        var field = cut.FindComponents<MoneyInput>().Where(f => f.Instance.Label == label).ElementAt(index);
        return cut.InvokeAsync(() => field.FindComponent<FluentTextInput>().Instance.ValueChanged.InvokeAsync(value));
    }

    /// <summary>Clicks the plain button with this text or accessible name.</summary>
    protected static Task PressAsync(IRenderedComponent<IComponent> cut, string name) =>
        cut.FindAll("button").First(b => (b.GetAttribute("aria-label") ?? b.TextContent.Trim()) == name).ClickAsync();

    protected static bool HasButton(IRenderedComponent<IComponent> cut, string text) =>
        cut.FindAll("fluent-button, fluent-anchor-button, button").Any(b => b.TextContent.Trim() == text);
}
