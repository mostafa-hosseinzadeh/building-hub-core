using BuildingHub.Infrastructure.Statements;

namespace BuildingHub.Infrastructure.Tests.Statements;

public sealed class BidiLineTests
{
    private static string Visual(string text, bool rtl) =>
        string.Join("|", BidiLine.VisualRuns(text, rtl).Select(r => (r.RightToLeft ? "R:" : "L:") + r.Text));

    [Theory]
    [InlineData("واحد ۷", "L:۷|R:واحد ")]
    [InlineData("۱٬۲۵۰٬۰۰۰", "L:۱٬۲۵۰٬۰۰۰")]
    [InlineData("۱۴۰۴/۰۱/۱۵", "L:۱۴۰۴/۰۱/۱۵")]
    [InlineData("شارژ ثابت فروردین ۱۴۰۴", "L:۱۴۰۴|R:شارژ ثابت فروردین ")]
    [InlineData("قبض برق (همراه بانک)", "R:قبض برق (همراه بانک)")]
    [InlineData("پرداخت از کارت 1234", "L:1234|R:پرداخت از کارت ")]
    [InlineData("واریز ABC 12 تومان", "R: تومان|L:ABC 12|R:واریز ")]
    public void Right_to_left_lines_keep_numbers_and_latin_left_to_right(string text, string expected) =>
        Assert.Equal(expected, Visual(text, rtl: true));

    [Theory]
    [InlineData("Unit 7", "L:Unit 7")]
    [InlineData("Paid by علی رضایی on 2025-04-04", "L:Paid by |R:علی رضایی|L: on 2025-04-04")]
    public void Left_to_right_lines_keep_persian_names_right_to_left(string text, string expected) =>
        Assert.Equal(expected, Visual(text, rtl: false));

    [Fact]
    public void Empty_text_has_no_runs() => Assert.Empty(BidiLine.VisualRuns(string.Empty, true));
}
