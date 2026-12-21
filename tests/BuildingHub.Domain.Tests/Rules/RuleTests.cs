using BuildingHub.Domain.Rules;

namespace BuildingHub.Domain.Tests.Rules;

/// <summary>Rules, their versions and settings (R-0006 FR-2, FR-4, FR-5).</summary>
public sealed class RuleTests
{
    // 1403/01/01, 1403/12/30 (a leap year), 1404/01/01, 1404/12/29 and 1405/01/01 of the official calendar.
    private static readonly DateOnly First1403 = new(2024, 3, 20);
    private static readonly DateOnly Last1403 = new(2025, 3, 20);
    private static readonly DateOnly First1404 = new(2025, 3, 21);
    private static readonly DateOnly Last1404 = new(2026, 3, 20);
    private static readonly DateOnly First1405 = new(2026, 3, 21);
    private static readonly RuleSettings Water = new(SplitMethod.Residents, VacancyTreatment.None, null, Proration.DayBased, 10_000, 5);

    [Fact]
    [Trait("AC", "R-0006.AC-3")]
    public void A_new_version_ends_the_one_before_it_on_the_day_before()
    {
        var rule = Plain(First1403);
        var first = rule.Versions.Single();
        Assert.Null(first.EffectiveTo);

        var second = rule.AddVersion(Text(First1404)).Value;
        var third = rule.AddVersion(Text(First1405)).Value;

        // 1403 has 366 days, 1404 has 365.
        Assert.Equal((Last1403, Last1404, (DateOnly?)null), (first.EffectiveTo, second.EffectiveTo, third.EffectiveTo));
        Assert.Equal([1, 2, 3], rule.Versions.Select(v => v.Number));
        Assert.Null(first.DecidedTo);
    }

    [Fact]
    public void A_version_keeps_an_earlier_end_of_its_own()
    {
        var end = First1403.AddDays(10);
        var rule = Plain(First1403, end);

        rule.AddVersion(Text(First1404));

        Assert.Equal(end, rule.Versions.First().EffectiveTo);
    }

    [Fact]
    public void A_version_starts_after_the_one_before_it_and_after_its_charges()
    {
        var rule = Plain(First1403);
        AssertError(rule.AddVersion(Text(First1403)).Errors, RuleErrors.StartTooEarly, "effectiveFrom");
        rule.Versions.Single().Use(First1404);
        AssertError(rule.AddVersion(Text(First1404)).Errors, RuleErrors.StartTooEarly, "effectiveFrom");

        Assert.True(rule.AddVersion(Text(First1404.AddDays(1))).IsSuccess);
        Assert.Equal(First1404, rule.Versions.First().EffectiveTo);
    }

    [Fact]
    [Trait("AC", "R-0006.AC-1")]
    public void A_version_that_a_charge_follows_is_neither_changed_nor_removed()
    {
        var rule = Plain(First1403);
        var version = rule.Versions.Single();
        version.Use(First1403.AddDays(30));
        version.Use(First1403.AddDays(9));

        Assert.Equal(First1403.AddDays(30), version.InUseThrough);
        Assert.Equal(RuleErrors.VersionInUse, Assert.Single(rule.ChangeVersion(version, Text(First1403, text: "Other"))).Code);
        Assert.Equal(RuleErrors.VersionInUse, Assert.Single(rule.RemoveVersion(version)).Code);
        Assert.Equal("متن", version.TextFa);
        Assert.Throws<InvalidOperationException>(() => version.Use(First1403.AddDays(-1)));
    }

    [Fact]
    public void Moving_or_removing_a_version_moves_the_end_of_the_one_before_it()
    {
        var rule = Plain(First1403, Last1404);
        var first = rule.Versions.Single();
        var second = rule.AddVersion(Text(First1404)).Value;

        // Earlier: the first ends at once. Later: only once the gap is closed, after the second was saved.
        Assert.Empty(rule.ChangeVersion(second, Text(First1404.AddDays(-5))));
        Assert.Equal(Last1403.AddDays(-5), first.EffectiveTo);
        Assert.Empty(rule.ChangeVersion(second, Text(First1404.AddDays(5))));
        Assert.Equal(Last1403.AddDays(-5), first.EffectiveTo);
        rule.CloseGaps();
        Assert.Equal(Last1403.AddDays(5), first.EffectiveTo);

        Assert.Empty(rule.RemoveVersion(second));
        rule.CloseGaps();
        Assert.Equal((Last1404, 1), (first.EffectiveTo, rule.LastVersionNumber));
    }

    [Fact]
    public void A_changed_version_stays_between_its_neighbours()
    {
        var rule = Plain(First1403);
        var second = rule.AddVersion(Text(First1404)).Value;
        rule.AddVersion(Text(First1405));

        AssertError(rule.ChangeVersion(second, Text(First1403)), RuleErrors.StartTooEarly, "effectiveFrom");
        AssertError(rule.ChangeVersion(second, Text(First1405)), "validation.out_of_range", "effectiveFrom");
        Assert.Empty(rule.ChangeVersion(second, Text(First1404, First1405.AddDays(40))));
        Assert.Equal((Last1404, First1405.AddDays(40)), (second.EffectiveTo, second.DecidedTo));
    }

    [Fact]
    public void A_rule_ends_without_a_replacement_by_a_decision()
    {
        var rule = Plain(First1403);
        rule.AddVersion(Text(First1404));
        var latest = rule.Versions.Last();
        latest.Use(First1404.AddDays(30));

        AssertError(rule.End(Last1403, 2), "validation.end_before_start", "lastDay");
        AssertError(rule.End(First1404.AddDays(29), 2), RuleErrors.EndTooEarly, "lastDay");
        Assert.Empty(rule.End(Last1404, 2));
        Assert.Equal((Last1404, 2L), (latest.EffectiveTo, latest.EndDecisionId));
        AssertError(rule.End(First1405, 2), "validation.out_of_range", "lastDay");

        // The rule may come back later.
        Assert.True(rule.AddVersion(Text(First1405.AddDays(30))).IsSuccess);
        Assert.Equal(Last1404, latest.EffectiveTo);
    }

    [Fact]
    public void A_new_end_of_a_version_replaces_the_decision_that_ended_the_rule()
    {
        var rule = Plain(First1403);
        var version = rule.Versions.Single();
        rule.End(Last1403, 2);

        Assert.Empty(rule.ChangeVersion(version, Text(First1403, Last1403, "Other")));
        Assert.Equal((Last1403, 2L), (version.EffectiveTo, version.EndDecisionId));
        Assert.Empty(rule.ChangeVersion(version, Text(First1403)));
        Assert.Equal((null, null), (version.EffectiveTo, version.EndDecisionId));
    }

    [Fact]
    public void Financial_rules_have_settings_and_the_others_have_none()
    {
        Assert.True(Rule.Create("قبض آب", " ", RuleCategory.Financial, Text(First1403) with { Settings = Water }).IsSuccess);
        AssertError(Rule.Create("قبض آب", null, RuleCategory.Financial, Text(First1403)).Errors, "validation.required", "version.settings");
        AssertError(Rule.Create("ساعت سکوت", null, RuleCategory.NonFinancial, Text(First1403) with { Settings = Water }).Errors, "validation.not_applicable", "version.settings");
    }

    [Theory]
    [InlineData(VacancyTreatment.Percentage, null, 0, 0, "validation.required", "vacancyPercent")]
    [InlineData(VacancyTreatment.Percentage, 0d, 0, 0, "validation.out_of_range", "vacancyPercent")]
    [InlineData(VacancyTreatment.Percentage, 100d, 0, 0, "validation.out_of_range", "vacancyPercent")]
    [InlineData(VacancyTreatment.Percentage, 33.333, 0, 0, "validation.out_of_range", "vacancyPercent")]
    [InlineData(VacancyTreatment.None, 50d, 0, 0, "validation.not_applicable", "vacancyPercent")]
    [InlineData(VacancyTreatment.Full, null, 500, 0, "validation.out_of_range", "roundingUnit")]
    [InlineData(VacancyTreatment.Full, null, 0, 10.01, "validation.out_of_range", "bufferPercent")]
    [InlineData(VacancyTreatment.Full, null, 0, -1, "validation.out_of_range", "bufferPercent")]
    public void Settings_out_of_their_range_are_refused(VacancyTreatment vacancy, double? percent, long rounding, double buffer, string code, string field)
    {
        var settings = new RuleSettings(SplitMethod.Area, vacancy, (decimal?)percent, Proration.PeriodEnd, rounding, (decimal)buffer);

        AssertError(Rule.Create("قبض گاز", null, RuleCategory.Financial, Text(First1403) with { Settings = settings }).Errors, code, $"version.settings.{field}");
    }

    [Fact]
    public void Names_and_the_persian_text_are_required()
    {
        var errors = Rule.Create(" ", null, RuleCategory.NonFinancial, Text(First1403, First1403.AddDays(-1), " ")).Errors;

        Assert.Equal(
            ["nameFa: validation.required", "version.effectiveTo: validation.end_before_start", "version.textFa: validation.required"],
            errors.Select(e => $"{e.Field}: {e.Code}"));
    }

    [Fact]
    public void A_decision_has_a_title_and_was_taken_by_today()
    {
        var today = First1404;
        Assert.True(Decision.Record(today, DecisionSource.Manager, " Minutes ", " ", today).IsSuccess);

        var errors = Decision.Record(today.AddDays(1), (DecisionSource)9, "", new string('a', Decision.NotesMaxLength + 1), today).Errors;

        Assert.Equal(["decisionDate", "source", "title", "notes"], errors.Select(e => e.Field));
    }

    private static Rule Plain(DateOnly from, DateOnly? to = null) => Rule.Create("ساعت سکوت", "Quiet hours", RuleCategory.NonFinancial, Text(from, to)).Value;

    private static RuleVersionInput Text(DateOnly from, DateOnly? to = null, string text = "متن") => new(1, from, to, text, null, null);

    private static void AssertError(IReadOnlyList<BuildingHub.Domain.Common.DomainError> errors, string code, string field) =>
        Assert.Equal((code, field), (Assert.Single(errors).Code, errors[0].Field));
}
