using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Files;
using BuildingHub.Contracts.Rules;
using BuildingHub.Web.Client.Components;
using BuildingHub.Web.Client.Features.Rules;
using Bunit;
using Microsoft.AspNetCore.Components.Forms;

namespace BuildingHub.Web.Client.Tests.Pages;

/// <summary>Decisions, rules and the rules in force (R-0006 FR-1 to FR-6, AC-1 to AC-3; prototypes/m2/decisions.html,
/// rules.html, active-rules.html). Synthetic data only.</summary>
public sealed class RulesPagesTests : FormTestContext
{
    private const string InBuilding = "buildings/sample-tower/";

    private static readonly DateTimeOffset Now = new(2026, 12, 21, 7, 12, 0, TimeSpan.Zero);

    private static readonly DecisionItem Autumn = new(2, new(2026, 12, 16), DecisionSource.BuildingMeeting, "Autumn meeting", 1, 0);
    private static readonly DecisionItem YearEnd = new(1, new(2026, 3, 11), DecisionSource.BuildingMeeting, "Year-end meeting", 2, 1);

    private static readonly DecisionDetails AutumnDetails = new(
        2, Autumn.DecisionDate, Autumn.Source, Autumn.Title, "17 of 24 apartments attended.", "Maryam Sample", Now, false, [new FileItem(31, "minutes.pdf", "application/pdf", 840_000)], []);

    private static readonly RuleSettings Settings = new(SplitMethod.Residents, VacancyTreatment.None, null, Proration.DayBased, 10_000, 5);

    private static readonly RuleVersionItem Second = new(
        12, 2, RuleVersionState.InForce, new(2026, 3, 21), null, null, "بر پایهٔ ساکنان", "Split by residents.", Settings,
        new RuleDecision(1, YearEnd.DecisionDate, YearEnd.Source, YearEnd.Title), null, new(2026, 12, 21));

    private static readonly RuleVersionItem Third = Second with
    {
        Id = 13,
        Number = 3,
        State = RuleVersionState.Upcoming,
        EffectiveFrom = new(2026, 12, 22),
        InUseThrough = null,
        TextEn = "From Dey, no buffer.",
        Decision = new RuleDecision(2, Autumn.DecisionDate, Autumn.Source, Autumn.Title),
    };

    private static readonly RuleItem Water = new(5, "قبض آب", "Water bill", RuleCategory.Financial, [Second]);

    private async Task ManagerAsync()
    {
        await SignInAsync(2, Role.Manager);
        Api.Json($"GET {InBuilding}decisions", new[] { Autumn, YearEnd }).Json($"GET {InBuilding}rules", new[] { Water }).Json($"GET {InBuilding}rules/5", Water)
           .Json($"GET {InBuilding}decisions/2", AutumnDetails);
    }

    private IRenderedComponent<RulePage> RenderRule()
    {
        var page = Render<RulePage>(p => p.Add(r => r.Id, 5));
        page.WaitForAssertion(() => Assert.Contains("Water bill", page.Find("h1").TextContent, StringComparison.Ordinal));
        return page;
    }

    [Fact]
    public async Task A_decision_is_recorded_with_its_files_r0006_fr1()
    {
        await ManagerAsync();
        Api.Json("POST files", new FileItem(41, "minutes.pdf", "application/pdf", 4)).Json($"POST {InBuilding}decisions", AutumnDetails);
        var page = Render<DecisionsPage>();
        page.WaitForAssertion(() => Assert.Contains("Year-end meeting", page.Markup, StringComparison.Ordinal));
        await ClickAsync(page, "Record decision");
        await ClickAsync(page, "Save");
        Assert.Contains("Required.", page.Markup, StringComparison.Ordinal);

        await DateAsync(page, "Decision date", Autumn.DecisionDate);
        await TypeAsync(page, "Title", "Autumn meeting");
        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("%PDF", "minutes.pdf"));
        page.WaitForAssertion(() => Assert.Contains("minutes.pdf", page.Find("ul.files").TextContent, StringComparison.Ordinal));
        await ClickAsync(page, "Save");

        Assert.Equal(
            "{\"decisionDate\":\"2026-12-16\",\"source\":\"BuildingMeeting\",\"title\":\"Autumn meeting\",\"notes\":null,\"fileIds\":[41]}",
            Api.Posts($"{InBuilding}decisions").Single().Body);
        Assert.EndsWith("sample-tower/decisions/2?recorded=true", Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_decision_in_use_takes_files_but_no_edits()
    {
        await ManagerAsync();
        Api.Json($"GET {InBuilding}decisions/2", AutumnDetails with { IsInUse = true, Rules = [new DecisionRule(5, "قبض آب", "Water bill", 13, 3, false)] })
           .Json("POST files", new FileItem(42, "signatures.jpg", "image/jpeg", 4))
           .Json($"POST {InBuilding}decisions/2/files", AutumnDetails);
        var page = Render<DecisionPage>(p => p.Add(d => d.Id, 2));

        page.WaitForAssertion(() => Assert.Contains("Water bill, version 3", page.Find("main, .card").TextContent, StringComparison.Ordinal));
        Assert.Equal("api/buildinghub/v1/buildings/sample-tower/files/31", page.Find("ul.files a").GetAttribute("href"));
        Assert.False(HasButton(page, "Edit"));
        await ClickAsync(page, "Add files");
        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary([1, 2, 3], "signatures.jpg"));
        page.WaitForAssertion(() => Assert.Contains("signatures.jpg", page.Markup, StringComparison.Ordinal));
        await ClickAsync(page, "Add files");

        Assert.Equal("{\"fileIds\":[42]}", Api.Posts($"{InBuilding}decisions/2/files").Single().Body);
        Assert.Contains("The files were added.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_decision_is_corrected_until_a_charge_follows_it()
    {
        await ManagerAsync();
        Api.Problem($"POST {InBuilding}decisions/2/update", HttpStatusCode.Conflict, ErrorCodes.DecisionInUse);
        var page = Render<DecisionPage>(p => p.Add(d => d.Id, 2));
        page.WaitForAssertion(() => Assert.True(HasButton(page, "Edit")));
        await ClickAsync(page, "Edit");
        await TypeAsync(page, "Title", "Autumn 1405 meeting");
        await ClickAsync(page, "Save");

        Assert.Contains("\"title\":\"Autumn 1405 meeting\",\"notes\":\"17 of 24", Api.Posts($"{InBuilding}decisions/2/update").Single().Body, StringComparison.Ordinal);
        Assert.Contains("Issued charges follow this decision", page.Find("[role=dialog]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rules_are_listed_with_their_settings_and_next_version()
    {
        await ManagerAsync();
        Api.Json($"GET {InBuilding}rules", new[] { Water with { Versions = [Third, Second with { EffectiveTo = new(2026, 12, 21) }] } });

        var page = Render<RulesPage>();

        page.WaitForAssertion(() => Assert.Contains("By number of residents · Vacant apartments: Pays nothing", page.Markup, StringComparison.Ordinal));
        Assert.Contains("Version 3 from 1405/10/01", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_financial_rule_is_added_with_its_settings_r0006_fr2()
    {
        await ManagerAsync();
        Api.Json($"POST {InBuilding}rules", Water);
        var page = Render<RulesPage>();
        page.WaitForAssertion(() => Assert.Contains("Water bill", page.Markup, StringComparison.Ordinal));
        await ClickAsync(page, "New rule");
        await TypeAsync(page, "Name in Persian", "قبض گاز");
        await ChooseAsync<SplitMethod>(page, "Split", s => s == SplitMethod.Area);
        await ChooseAsync<VacancyTreatment>(page, "Vacant apartments", v => v == VacancyTreatment.Percentage);
        await TypeAsync(page, "Collection buffer (%)", "11");
        await DateAsync(page, "In force from", new DateOnly(2026, 12, 22));
        await TypeAreaAsync(page, "Rule text in Persian", "بر پایهٔ متراژ");
        await ClickAsync(page, "Add rule");
        Assert.Empty(Api.Posts($"{InBuilding}rules"));

        await TypeAsync(page, "Vacant apartments pay (%)", "۵۰");
        await TypeAsync(page, "Collection buffer (%)", "2.5");
        await ClickAsync(page, "Add rule");

        var body = Api.Posts($"{InBuilding}rules").Single().Body;
        Assert.Contains("\"category\":\"Financial\",\"version\":{\"decisionId\":2,\"effectiveFrom\":\"2026-12-22\",\"effectiveTo\":null", body, StringComparison.Ordinal);
        Assert.Contains("\"settings\":{\"splitMethod\":\"Area\",\"vacancy\":\"Percentage\",\"vacancyPercent\":50,\"proration\":\"DayBased\",\"roundingUnit\":0,\"bufferPercent\":2.5}", body, StringComparison.Ordinal);
        Assert.EndsWith("sample-tower/rules/5?added=true", Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_non_financial_rule_is_text_only()
    {
        await ManagerAsync();
        Api.Json($"POST {InBuilding}rules", Water);
        var page = Render<RulesPage>();
        page.WaitForAssertion(() => Assert.Contains("Water bill", page.Markup, StringComparison.Ordinal));
        await ClickAsync(page, "New rule");
        var category = page.FindComponents<RadioField<RuleCategory>>().Single();
        await page.InvokeAsync(() => category.Instance.ValueChanged.InvokeAsync(RuleCategory.NonFinancial));
        Assert.Empty(page.FindComponents<ChoiceField<SplitMethod>>());
        await TypeAsync(page, "Name in Persian", "ساعت سکوت");
        await DateAsync(page, "In force from", new DateOnly(2026, 12, 22));
        await TypeAreaAsync(page, "Rule text in Persian", "از 14 تا 16");
        await ClickAsync(page, "Add rule");

        Assert.Contains("\"settings\":null", Api.Posts($"{InBuilding}rules").Single().Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_version_ends_the_one_before_it_r0006_ac3()
    {
        await ManagerAsync();
        Api.Json($"POST {InBuilding}rules/5/versions", Water with { Versions = [Third, Second with { EffectiveTo = new(2026, 12, 21) }] });
        var page = RenderRule();
        Assert.Contains("Issued charges up to 1405/09/30 follow this version", page.Markup, StringComparison.Ordinal);
        Assert.False(HasButton(page, "Edit"));

        await ClickAsync(page, "New version");
        await DateAsync(page, "In force from", new DateOnly(2026, 12, 22));
        Assert.Contains("Version 2 then ends by itself on 1405/09/30.", page.FindComponents<DateField>()[0].Instance.Hint, StringComparison.Ordinal);
        await ClickAsync(page, "Add version");

        Assert.Contains("\"decisionId\":2,\"effectiveFrom\":\"2026-12-22\"", Api.Posts($"{InBuilding}rules/5/versions").Single().Body, StringComparison.Ordinal);
        Assert.Contains("Version 3 was added.", page.Markup, StringComparison.Ordinal);
        Assert.Contains("From 1405/01/01 to 1405/09/30", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_start_within_charged_days_names_the_first_day_that_works()
    {
        await ManagerAsync();
        Api.Problem($"POST {InBuilding}rules/5/versions", HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest, ("effectiveFrom", ErrorCodes.RuleStartTooEarly));
        var page = RenderRule();
        await ClickAsync(page, "New version");
        await DateAsync(page, "In force from", new DateOnly(2026, 11, 22));
        await ClickAsync(page, "Add version");

        Assert.Equal("Charges up to 1405/09/30 already follow version 2. This version can start on 1405/10/01 or later.", page.FindComponents<DateField>()[0].Instance.Error);
    }

    [Fact]
    public async Task An_edit_overtaken_by_a_charge_is_kept_and_saved_as_a_new_version_r0006_ac1()
    {
        await ManagerAsync();
        var free = Water with { Versions = [Second with { InUseThrough = null }] };
        Api.Json($"GET {InBuilding}rules/5", free).Problem($"POST {InBuilding}rules/5/versions/12/update", HttpStatusCode.Conflict, ErrorCodes.RuleVersionInUse);
        var page = RenderRule();
        await ClickAsync(page, "Edit");
        await TypeAreaAsync(page, "Rule text in Persian", "متن تازه");
        Api.Json($"GET {InBuilding}rules/5", Water).Json($"POST {InBuilding}rules/5/versions", Water with { Versions = [Third, Second] });
        await ClickAsync(page, "Save");

        Assert.Contains("Your text is kept.", page.Markup, StringComparison.Ordinal);
        await ClickAsync(page, "Save as a new version");
        await DateAsync(page, "In force from", new DateOnly(2026, 12, 22));
        await ClickAsync(page, "Add version");

        Assert.Contains(System.Text.Json.JsonSerializer.Serialize("متن تازه").Trim('"'), Api.Posts($"{InBuilding}rules/5/versions").Single().Body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Removing_the_only_version_removes_the_rule()
    {
        await ManagerAsync();
        Api.Json($"GET {InBuilding}rules/5", Water with { Versions = [Third] }).Json($"POST {InBuilding}rules/5/versions/13/delete", Array.Empty<RuleItem>());
        var page = RenderRule();
        await ClickAsync(page, "Remove");
        Assert.Contains("the rule is removed with it", page.Markup, StringComparison.Ordinal);
        await ClickAsync(page, "Remove");

        Assert.EndsWith("sample-tower/rules?removed=true", Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_rule_ends_with_a_decision_r0006_fr4()
    {
        await ManagerAsync();
        Api.Json($"POST {InBuilding}rules/5/end", Water with { Versions = [Second with { EffectiveTo = new(2027, 3, 20) }] });
        var page = RenderRule();
        await ClickAsync(page, "End this rule");
        await DateAsync(page, "Last day in force", new DateOnly(2027, 3, 20));
        await ClickAsync(page, "End rule");

        Assert.Equal("{\"lastDay\":\"2027-03-20\",\"decisionId\":2}", Api.Posts($"{InBuilding}rules/5/end").Single().Body);
        Assert.Contains("The rule ends on 1405/12/29.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_auditor_reads_rules_and_decisions_without_actions()
    {
        await SignInAsync(3, Role.Auditor);
        Api.Json($"GET {InBuilding}decisions", new[] { Autumn }).Json($"GET {InBuilding}rules/5", Water with { Versions = [Third, Second] }).Json($"GET {InBuilding}decisions/2", AutumnDetails);

        var rule = RenderRule();
        Assert.False(HasButton(rule, "New version"));
        Assert.False(HasButton(rule, "Edit"));
        var decision = Render<DecisionPage>(p => p.Add(d => d.Id, 2));
        decision.WaitForAssertion(() => Assert.Contains("minutes.pdf", decision.Markup, StringComparison.Ordinal));
        Assert.False(HasButton(decision, "Add files"));
    }

    [Fact]
    public async Task Members_read_the_rules_in_force_with_their_history_r0006_fr6()
    {
        await SignInAsync(4, Role.Resident);
        var meeting = new DecisionReference(DecisionSource.BuildingMeeting, YearEnd.DecisionDate);
        Api.Json($"GET {InBuilding}rules/in-force", new RulesInForceResponse(
            new(2026, 12, 21),
            [
                new(5, "قبض آب", "Water bill", RuleCategory.Financial, new(2, new(2026, 3, 21), new(2026, 12, 21), "بر پایهٔ ساکنان", "Split by residents.", meeting),
                    new(3, new(2026, 12, 22), null, "از دی", "From Dey, no buffer.", meeting), [new(1, new(2025, 3, 21), new(2026, 3, 20), "قدیم", "Old text.", meeting)]),
                new(6, "ساعت سکوت", null, RuleCategory.NonFinancial, new(1, new(2025, 3, 21), null, "از 14 تا 16", null, new(DecisionSource.Manager, new(2025, 3, 5))), null, []),
            ],
            [new(7, "استخر", "Pool hours", RuleCategory.NonFinancial, null, null, [new(1, new(2025, 5, 22), new(2025, 9, 22), "باز", "Open 9 to 21.", meeting)])]));

        var page = Render<RulesInForcePage>();

        page.WaitForAssertion(() => Assert.Contains("The rules of Sample Tower today, 1405/09/30.", page.Markup, StringComparison.Ordinal));
        Assert.Equal(["Costs", "Living in the building"], page.FindAll("h2").Select(h => h.TextContent));
        Assert.Contains("Changes on 1405/10/01:", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Building meeting, 1404/12/20", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Earlier versions (1)", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Rules no longer in force (1)", page.Markup, StringComparison.Ordinal);
        // Without English the Persian text shows, marked as Persian for screen readers.
        Assert.Equal("fa", page.FindAll("article")[1].QuerySelector("h3 span")!.GetAttribute("lang"));
    }
}
