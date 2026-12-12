using BuildingHub.Web.Client.Components;
using Bunit;
using Microsoft.FluentUI.AspNetCore.Components;

namespace BuildingHub.Web.Client.Tests.Components;

public sealed class JalaliDatePickerTests : ClientTestContext
{
    [Theory]
    [InlineData("1404/02/11")]
    [InlineData("۱۴۰۴/۰۲/۱۱")]
    [InlineData("1404-2-11")]
    public async Task Typed_date_in_any_digits_binds_the_gregorian_date(string typed)
    {
        DateOnly? bound = null;
        var picker = Render<JalaliDatePicker>(p => p
            .Add(x => x.Label, "Date")
            .Add(x => x.ValueChanged, (DateOnly? v) => bound = v));

        await picker.InvokeAsync(() => picker.FindComponent<FluentTextInput>().Instance.ValueChanged.InvokeAsync(typed));

        Assert.Equal(new DateOnly(2025, 5, 1), bound);
        Assert.Equal("۱۴۰۴/۰۲/۱۱", picker.FindComponent<FluentTextInput>().Instance.Value);
    }

    [Fact]
    public async Task Invalid_date_shows_an_error_and_keeps_the_value()
    {
        var changes = 0;
        var picker = Render<JalaliDatePicker>(p => p
            .Add(x => x.Label, "Date")
            .Add(x => x.Value, new DateOnly(2025, 3, 21))
            .Add(x => x.ValueChanged, (DateOnly? _) => changes++));

        await picker.InvokeAsync(() => picker.FindComponent<FluentTextInput>().Instance.ValueChanged.InvokeAsync("1404/12/30"));

        var input = picker.FindComponent<FluentTextInput>().Instance;
        Assert.Equal(MessageState.Error, input.MessageState);
        Assert.Equal(0, changes);
    }

    [Fact]
    public void Existing_value_is_shown_in_persian_digits() =>
        Assert.Equal("۱۴۰۳/۱۲/۳۰", Render<JalaliDatePicker>(p => p
            .Add(x => x.Label, "Date")
            .Add(x => x.Value, new DateOnly(2025, 3, 20))).FindComponent<FluentTextInput>().Instance.Value);

    [Theory]
    [InlineData(2025, 2, 19, 30)] // Esfand 1403, a leap year
    [InlineData(2024, 3, 1, 29)] // Esfand 1402, a common year
    [InlineData(2025, 1, 1, 30)] // Dey 1403
    [InlineData(2025, 4, 1, 31)] // Farvardin 1404
    public async Task Month_grid_has_the_days_of_the_official_month(int year, int month, int day, int expectedDays)
    {
        var picker = Render<JalaliDatePicker>(p => p
            .Add(x => x.Label, "Date")
            .Add(x => x.Value, new DateOnly(year, month, day)));

        await picker.InvokeAsync(() => picker.FindAll("fluent-button")[0].Click());

        Assert.Equal(expectedDays, picker.FindAll("button.day").Count);
    }

    [Fact]
    public async Task Grid_starts_the_week_on_saturday()
    {
        // 1 Farvardin 1404 (2025-03-21) is a Friday: the last column of the first row.
        var picker = Render<JalaliDatePicker>(p => p
            .Add(x => x.Label, "Date")
            .Add(x => x.Value, new DateOnly(2025, 3, 21)));

        await picker.InvokeAsync(() => picker.FindAll("fluent-button")[0].Click());

        var firstRow = picker.FindAll("tbody tr")[0].QuerySelectorAll("td");
        Assert.Equal(7, firstRow.Length);
        Assert.All(firstRow.Take(6), cell => Assert.Empty(cell.TextContent.Trim()));
        Assert.Equal("۱", firstRow[6].TextContent.Trim());
        Assert.Equal("ش", picker.FindAll("thead th")[0].TextContent);
    }

    [Fact]
    public async Task Clicking_a_day_binds_it_and_closes_the_grid()
    {
        DateOnly? bound = null;
        var picker = Render<JalaliDatePicker>(p => p
            .Add(x => x.Label, "Date")
            .Add(x => x.Value, new DateOnly(2025, 3, 21))
            .Add(x => x.ValueChanged, (DateOnly? v) => bound = v));

        await picker.InvokeAsync(() => picker.FindAll("fluent-button")[0].Click());
        await picker.InvokeAsync(() => picker.FindAll("button.day")[9].Click());

        Assert.Equal(new DateOnly(2025, 3, 30), bound);
        Assert.Empty(picker.FindAll("button.day"));
    }

    [Fact]
    public async Task Empty_picker_opens_on_the_month_of_today()
    {
        // Regression: with no value the first render did not set the viewed month and the grid crashed.
        var picker = Render<JalaliDatePicker>(p => p
            .Add(x => x.Label, "Date")
            .Add(x => x.Today, new DateOnly(2025, 5, 1)));

        await picker.InvokeAsync(() => picker.FindAll("fluent-button")[0].Click());

        Assert.Equal(31, picker.FindAll("button.day").Count);
        Assert.Contains("اردیبهشت", picker.Find(".month-title").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Empty_picker_without_today_opens_on_the_current_month()
    {
        var picker = Render<JalaliDatePicker>(p => p.Add(x => x.Label, "Date"));

        await picker.InvokeAsync(() => picker.FindAll("fluent-button")[0].Click());

        Assert.InRange(picker.FindAll("button.day").Count, 29, 31);
    }
}
