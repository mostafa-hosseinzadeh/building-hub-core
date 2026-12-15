using BuildingHub.Domain.Identity;

namespace BuildingHub.Domain.Tests.Identity;

/// <summary>The name check of an acceptance (ADR 0021 point 4, fault 3; R-0023 AC-8). Synthetic names only.</summary>
public sealed class PersonNamesTests
{
    [Theory]
    [InlineData("علی", "کریمی", "علي", "كريمي")]
    [InlineData("محمد‌رضا", "نیک‌نام", "محمد رضا", "نیک نام")]
    [InlineData("محمدرضا", "نیکنام", "محمد رضا", "نیک‌ نام")]
    [InlineData("Sample", "Owner", "sample", " OWNER ")]
    [InlineData("مریم", "یزدی", "مرىم", "یزدي")]
    public void Arabic_letters_spaces_half_spaces_and_case_do_not_matter(string firstA, string lastA, string firstB, string lastB) =>
        Assert.True(PersonNames.Same(firstA, lastA, firstB, lastB));

    [Theory]
    [InlineData("Reza", "Azmayeshi", "Nasrin", "Farzi")]
    [InlineData("علی", "کریمی", "علی", "کریم")]
    public void Different_names_differ(string firstA, string lastA, string firstB, string lastB) =>
        Assert.False(PersonNames.Same(firstA, lastA, firstB, lastB));
}
