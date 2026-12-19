using BuildingHub.Web.Client.Formatting;

namespace BuildingHub.Web.Client.Tests.Formatting;

/// <summary>Storage sizes in the administrator's building list (R-0023 FR-9).</summary>
public sealed class SizeTextTests
{
    [Theory]
    [InlineData(0L, "0 B")]
    [InlineData(1023L, "1023 B")]
    [InlineData(1536L, "1.5 KB")]
    [InlineData(120L * 1024 * 1024, "120 MB")]
    [InlineData(2L * 1024 * 1024 * 1024, "2 GB")]
    public void Sizes_step_by_1024_in_western_digits(long bytes, string expected) => Assert.Equal(expected, SizeText.Format(bytes));
}
