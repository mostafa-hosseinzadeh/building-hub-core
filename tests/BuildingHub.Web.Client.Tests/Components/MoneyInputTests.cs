using BuildingHub.Web.Client.Components;
using Bunit;
using Microsoft.FluentUI.AspNetCore.Components;

namespace BuildingHub.Web.Client.Tests.Components;

public sealed class MoneyInputTests : ClientTestContext
{
    [Theory]
    [InlineData("۱٬۲۵۰٬۰۰۰")]
    [InlineData("1,250,000")]
    [InlineData("١٢٥٠٠٠٠")]
    [InlineData(" 1 250 000 ")]
    public async Task Any_digits_and_separators_bind_whole_rials(string typed)
    {
        long? bound = null;
        var input = Render<MoneyInput>(p => p
            .Add(x => x.Label, "Amount")
            .Add(x => x.ValueChanged, (long? v) => bound = v));

        await input.InvokeAsync(() => input.FindComponent<FluentTextInput>().Instance.ValueChanged.InvokeAsync(typed));

        Assert.Equal(1_250_000, bound);
        Assert.Equal("۱٬۲۵۰٬۰۰۰", input.FindComponent<FluentTextInput>().Instance.Value);
    }

    [Theory]
    [InlineData("12.5")]
    [InlineData("abc")]
    [InlineData("99999999999999999999")]
    public async Task Non_whole_amounts_are_refused(string typed)
    {
        var changes = 0;
        var input = Render<MoneyInput>(p => p
            .Add(x => x.Label, "Amount")
            .Add(x => x.ValueChanged, (long? _) => changes++));

        await input.InvokeAsync(() => input.FindComponent<FluentTextInput>().Instance.ValueChanged.InvokeAsync(typed));

        Assert.Equal(MessageState.Error, input.FindComponent<FluentTextInput>().Instance.MessageState);
        Assert.Equal(0, changes);
    }
}

public sealed class MoneyInputEnglishTests() : ClientTestContext("en")
{
    [Fact]
    public void English_shows_western_digits_with_commas() =>
        Assert.Equal("1,250,000", Render<MoneyInput>(p => p
            .Add(x => x.Label, "Amount")
            .Add(x => x.Value, 1_250_000L)).FindComponent<FluentTextInput>().Instance.Value);
}
