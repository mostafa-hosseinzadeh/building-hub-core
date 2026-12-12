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

        Assert.Equal(expectedDays, picker.FindAll("button.day:not(.other-month)").Count);
    }

    [Fact]
    public async Task Grid_starts_the_week_on_saturday_with_the_previous_months_days()
    {
        // 1 Farvardin 1404 (2025-03-21) is a Friday: the last column of the first row, after Esfand 25–30.
        var picker = Render<JalaliDatePicker>(p => p
            .Add(x => x.Label, "Date")
            .Add(x => x.Value, new DateOnly(2025, 3, 21)));

        await picker.InvokeAsync(() => picker.FindAll("fluent-button")[0].Click());

        var firstRow = picker.FindAll("tbody tr")[0].QuerySelectorAll("button.day");
        Assert.Equal(7, firstRow.Length);
        Assert.All(firstRow.Take(6), day => Assert.Contains("other-month", day.ClassName, StringComparison.Ordinal));
        Assert.Equal("۱", firstRow[6].TextContent.Trim());
        Assert.Equal("۲۵", firstRow[0].TextContent.Trim()); // Esfand 1403 has 30 days
        Assert.Equal("ش", picker.FindAll("thead th")[0].TextContent);
        Assert.Equal(6, picker.FindAll("tbody tr").Count);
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
        await picker.InvokeAsync(() => picker.FindAll("button.day:not(.other-month)")[9].Click());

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

        Assert.Equal(31, picker.FindAll("button.day:not(.other-month)").Count);
        Assert.Contains("اردیبهشت", picker.Find(".days-pane .title").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Empty_picker_without_today_opens_on_the_current_month()
    {
        var picker = Render<JalaliDatePicker>(p => p.Add(x => x.Label, "Date"));

        await picker.InvokeAsync(() => picker.FindAll("fluent-button")[0].Click());

        Assert.InRange(picker.FindAll("button.day:not(.other-month)").Count, 29, 31);
    }

    [Fact]
    public async Task Today_is_marked_and_go_to_today_returns_to_its_month()
    {
        var picker = Render<JalaliDatePicker>(p => p
            .Add(x => x.Label, "Date")
            .Add(x => x.Value, new DateOnly(2025, 3, 21))
            .Add(x => x.Today, new DateOnly(2025, 5, 1)));

        await picker.InvokeAsync(() => picker.FindAll("fluent-button")[0].Click());
        Assert.Contains("فروردین", picker.Find(".days-pane .title").TextContent, StringComparison.Ordinal);
        Assert.Empty(picker.FindAll("button.day.today"));

        await picker.InvokeAsync(() => picker.Find("button.go-today").Click());

        Assert.Contains("اردیبهشت", picker.Find(".days-pane .title").TextContent, StringComparison.Ordinal);
        var today = picker.Find("button.day.today");
        Assert.Equal("۱۱", today.TextContent.Trim());
        Assert.Equal("date", today.GetAttribute("aria-current"));
        Assert.True(picker.Find("button.go-today").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Choosing_a_year_and_a_month_shows_that_month()
    {
        var picker = Render<JalaliDatePicker>(p => p
            .Add(x => x.Label, "Date")
            .Add(x => x.Value, new DateOnly(2025, 3, 21)));

        await picker.InvokeAsync(() => picker.FindAll("fluent-button")[0].Click());
        Assert.Equal(12, picker.FindAll(".months-pane button.choice").Count);
        Assert.Equal("فروردین", picker.FindAll(".months-pane button.choice")[0].TextContent);

        await picker.InvokeAsync(() => picker.Find(".months-pane .title").Click());
        var years = picker.FindAll(".months-pane button.choice");
        Assert.Equal(12, years.Count);
        await picker.InvokeAsync(() => years.Single(b => b.TextContent == "۱۴۰۰").Click());
        await picker.InvokeAsync(() => picker.FindAll(".months-pane button.choice")[11].Click());

        Assert.Equal("اسفند ۱۴۰۰", picker.Find(".days-pane .title").TextContent);
        Assert.Equal(29, picker.FindAll("button.day:not(.other-month)").Count);
    }

    [Fact]
    public async Task Choosing_a_day_of_the_next_month_binds_it()
    {
        DateOnly? bound = null;
        var picker = Render<JalaliDatePicker>(p => p
            .Add(x => x.Label, "Date")
            .Add(x => x.Value, new DateOnly(2025, 3, 21))
            .Add(x => x.ValueChanged, (DateOnly? v) => bound = v));

        await picker.InvokeAsync(() => picker.FindAll("fluent-button")[0].Click());
        await picker.InvokeAsync(() => picker.FindAll("button.day.other-month")[^1].Click());

        // Six weeks: six Esfand days, the 31 days of Farvardin, then Ordibehesht 1–5 (2025-04-21 to 2025-04-25).
        Assert.Equal(new DateOnly(2025, 4, 25), bound);
    }
}
