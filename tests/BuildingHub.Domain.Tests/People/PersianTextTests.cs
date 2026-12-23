using BuildingHub.Domain.Common;
using BuildingHub.Domain.Files;

namespace BuildingHub.Domain.Tests.People;

/// <summary>One spelling for text typed on different keyboards. Escapes, because the letters look the same.</summary>
public sealed class PersianTextTests
{
    [Theory]
    [InlineData("\u0643\u0627\u0641\u064A", "\u06A9\u0627\u0641\u06CC")] // Arabic kaf and yeh
    [InlineData("\uFB8E\uFB8F\uFB90\uFB91", "\u06A9\u06A9\u06A9\u06A9")] // presentation forms of kaf
    [InlineData("\u0645\u0627\u06BE", "\u0645\u0627\u0647")] // heh doachashmee
    [InlineData("\u06F1\u06F4\u06F0\u06F5 \u0661\u0662", "1405 12")] // Persian and Arabic digits
    [InlineData(" a\u00A0b ", "a b")] // no-break space
    [InlineData("\u0645\u06CC\u200C\u0634\u0648\u062F", "\u0645\u06CC\u200C\u0634\u0648\u062F")] // a half-space is spelling
    [InlineData("\u0631\u0626\u06CC\u0633", "\u0631\u0626\u06CC\u0633")] // yeh with hamza stays
    [InlineData("line 1\nline 2", "line 1\nline 2")]
    [InlineData(" \u00A0 ", null)]
    [InlineData(null, null)]
    public void Text_is_cleaned_for_storing(string? typed, string? stored) => Assert.Equal(stored, PersianText.Clean(typed));

    [Fact]
    public void A_search_phrase_has_a_space_for_each_half_space()
    {
        Assert.Equal("\u0645\u06CC \u0634\u0648\u062F 5", PersianText.SearchPhrase(" \u0645\u064A\u200C\u0634\u0648\u062F \u06F5"));
        Assert.Equal("", PersianText.SearchPhrase("\u200C"));
    }

    [Fact]
    public void Checked_texts_and_file_names_are_cleaned()
    {
        List<DomainError> errors = [];
        Assert.Equal("\u06CC 5", TextRules.RequiredText(" \u064A \u06F5 ", 10, "f", errors));
        Assert.Equal("\u06A9", TextRules.OptionalText("\u0643", 10, "f", errors));
        Assert.Null(TextRules.OptionalText("\u00A0", 10, "f", errors));
        Assert.Empty(errors);
        Assert.StartsWith("\u06A9 12.", StoredFile.CleanName("\u0643 \u06F1\u06F2", FileType.Pdf), StringComparison.Ordinal);
    }
}
