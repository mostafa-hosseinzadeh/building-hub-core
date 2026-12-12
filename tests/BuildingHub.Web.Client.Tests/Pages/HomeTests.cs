using BuildingHub.Web.Client.Components;
using BuildingHub.Web.Client.Pages;
using Bunit;
using Microsoft.FluentUI.AspNetCore.Components;

namespace BuildingHub.Web.Client.Tests.Pages;

public sealed class HomeTests : ClientTestContext
{
    [Fact]
    public void Sample_payments_show_jalali_dates_and_amounts_in_persian_digits()
    {
        var page = Render<Home>();

        var firstRow = page.FindAll(".payments tbody tr")[0].TextContent;
        Assert.Contains("۱۴۰۴/۰۱/۰۵", firstRow, StringComparison.Ordinal);
        Assert.Contains("۱٬۵۰۰٬۰۰۰", firstRow, StringComparison.Ordinal);
        Assert.Contains("۴٬۱۳۰٬۰۰۰", page.Find(".payments tfoot").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Incomplete_form_is_refused()
    {
        var page = Render<Home>();

        await page.InvokeAsync(() => AddButton(page).Instance.OnClick.InvokeAsync());

        Assert.Equal(3, page.FindAll(".payments tbody tr").Count);
        Assert.Contains(page.FindComponents<FluentMessageBar>(), bar => bar.Instance.Intent == MessageBarIntent.Error);
    }

    [Fact]
    public async Task Complete_form_adds_a_payment_in_date_order()
    {
        var page = Render<Home>();

        await page.InvokeAsync(() => page.FindComponent<FluentSelect<int, int>>().Instance.ValueChanged.InvokeAsync(2));
        await page.InvokeAsync(() => page.FindComponent<JalaliDatePicker>().FindComponent<FluentTextInput>().Instance.ValueChanged.InvokeAsync("1404/01/10"));
        await page.InvokeAsync(() => page.FindComponent<MoneyInput>().FindComponent<FluentTextInput>().Instance.ValueChanged.InvokeAsync("750000"));
        await page.InvokeAsync(() => AddButton(page).Instance.OnClick.InvokeAsync());

        var rows = page.FindAll(".payments tbody tr");
        Assert.Equal(4, rows.Count);
        Assert.Contains("۱۴۰۴/۰۱/۱۰", rows[1].TextContent, StringComparison.Ordinal);
        Assert.Contains("واحد ۲", rows[1].TextContent, StringComparison.Ordinal);
        Assert.Contains("۴٬۸۸۰٬۰۰۰", page.Find(".payments tfoot").TextContent, StringComparison.Ordinal);
    }

    private static IRenderedComponent<FluentButton> AddButton(IRenderedComponent<Home> page) =>
        page.FindComponents<FluentButton>().First(b => b.Instance.Appearance == ButtonAppearance.Primary);
}
