using System.Net;
using BuildingHub.Contracts.Files;
using BuildingHub.Contracts.Rules;
using BuildingHub.Domain.Access;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using BuildingHub.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using static BuildingHub.Integration.Tests.Ledger.LedgerData;
using static BuildingHub.Integration.Tests.People.PeopleData;

namespace BuildingHub.Integration.Tests.Rules;

/// <summary>Decisions with their files, rules and versions, and the rules every member reads (R-0006), on 1405/09/30.
/// The tests set the use of a version themselves; <see cref="Charges.ChargeTests"/> issues a charge that follows one. Runs on both engines. Synthetic data
/// only.</summary>
public sealed class RuleTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Building = "buildings/sample-tower";
    private const string Decisions = Building + "/decisions";
    private const string Rules = Building + "/rules";
    private const string ResidentPassword = "resident-pass-7710-r";
    private static readonly RuleSettings Water = new(SplitMethod.Residents, VacancyTreatment.Percentage, 33.25m, Proration.DayBased, 10_000, 2.5m);

    private AppHost _host = null!;
    private ApiClient _manager = null!;
    private long _decision;

    public async ValueTask InitializeAsync()
    {
        _host = await StartAsync(database);
        _manager = await ManagerAsync(_host);
        _decision = (await _manager.PostOkAsync<DecisionDetails>(Decisions, Meeting(First1403))).Id;
    }

    public async ValueTask DisposeAsync()
    {
        _manager.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    [Trait("AC", "R-0006.AC-3")]
    public async Task A_new_version_ends_the_one_before_it()
    {
        var rule = await AddRuleAsync(First1403, settings: Water);
        Assert.Equal((RuleVersionState.InForce, null, Water), (rule.Versions[0].State, rule.Versions[0].EffectiveTo, rule.Versions[0].Settings));

        rule = await AddVersionAsync(rule.Id, First1404, settings: Water);
        rule = await AddVersionAsync(rule.Id, First1406, settings: Water with { Vacancy = VacancyTreatment.None, VacancyPercent = null });

        // 1403 is a leap year, so its last day is 1403/12/30.
        Assert.Equal(
            [(3, RuleVersionState.Upcoming, First1406, (DateOnly?)null), (2, RuleVersionState.InForce, First1404, Last1405), (1, RuleVersionState.Ended, First1403, Last1403)],
            rule.Versions.Select(v => (v.Number, v.State, v.EffectiveFrom, v.EffectiveTo)));
        Assert.True(await AuditedAsync(_host, "rules.version_added"));
    }

    [Fact]
    [Trait("AC", "R-0006.AC-1")]
    public async Task A_version_an_issued_charge_follows_is_fixed_and_so_is_its_decision()
    {
        var rule = await AddRuleAsync(First1403, settings: Water);
        var version = rule.Versions[0].Id;
        await UseAsync(version, Today);

        await AssertRefusedAsync(await _manager.PostAsync($"{Rules}/{rule.Id}/versions/{version}/update", Version(First1403, settings: Water)), HttpStatusCode.Conflict, "rules.version_in_use");
        await AssertRefusedAsync(await _manager.PostAsync($"{Rules}/{rule.Id}/versions/{version}/delete", null), HttpStatusCode.Conflict, "rules.version_in_use");
        await AssertRefusedAsync(await _manager.PostAsync($"{Decisions}/{_decision}/update", Update("Other")), HttpStatusCode.Conflict, "rules.decision_in_use");
        await AssertFieldsAsync(await _manager.PostAsync($"{Rules}/{rule.Id}/versions", Version(Today, settings: Water)), "effectiveFrom: rules.start_too_early");
        await AssertFieldsAsync(await _manager.PostAsync($"{Rules}/{rule.Id}/end", new EndRuleRequest(Today.AddDays(-1), _decision)), "lastDay: rules.end_too_early");

        // Files may still be added, and a new version replaces the rule.
        var minutes = await _manager.UploadOkAsync(SampleImages.Pdf(), "minutes.pdf");
        var decision = await _manager.PostOkAsync<DecisionDetails>($"{Decisions}/{_decision}/files", new AddDecisionFilesRequest([minutes.Id]));
        Assert.True(decision.IsInUse);
        Assert.Equal([minutes], decision.Files);
        rule = await AddVersionAsync(rule.Id, Today.AddDays(1), settings: Water);
        Assert.Equal((Today, Today), (rule.Versions[1].EffectiveTo, rule.Versions[1].InUseThrough));
    }

    [Fact]
    public async Task Moving_and_removing_versions_moves_the_end_of_the_one_before()
    {
        var rule = await AddRuleAsync(First1403);
        rule = await AddVersionAsync(rule.Id, First1405);
        var second = rule.Versions[0].Id;

        foreach (var start in new[] { First1404, First1406, First1405 })
        {
            rule = await _manager.PostOkAsync<RuleItem>($"{Rules}/{rule.Id}/versions/{second}/update", Version(start, text: "متن تازه"));
            Assert.Equal((start, "متن تازه", start.AddDays(-1)), (rule.Versions[0].EffectiveFrom, rule.Versions[0].TextFa, rule.Versions[1].EffectiveTo));
        }

        rule = Assert.Single(await _manager.PostOkAsync<IReadOnlyList<RuleItem>>($"{Rules}/{rule.Id}/versions/{second}/delete", null));
        Assert.Null(Assert.Single(rule.Versions).EffectiveTo);

        // The rule goes with its only version.
        Assert.Empty(await _manager.PostOkAsync<IReadOnlyList<RuleItem>>($"{Rules}/{rule.Id}/versions/{rule.Versions[0].Id}/delete", null));
        await AssertRefusedAsync(await _manager.GetAsync($"{Rules}/{rule.Id}"), HttpStatusCode.NotFound, "http.not_found");
        Assert.True(await AuditedAsync(_host, "rules.version_changed") && await AuditedAsync(_host, "rules.version_removed"));
    }

    [Fact]
    public async Task The_settings_of_a_version_change_until_a_charge_follows_it()
    {
        var rule = await AddRuleAsync(First1403, settings: Water);
        var path = $"{Rules}/{rule.Id}/versions/{rule.Versions[0].Id}/update";
        var gas = new RuleSettings(SplitMethod.Area, VacancyTreatment.None, null, Proration.PeriodEnd, 0, 0);

        await _manager.PostOkAsync<RuleItem>(path, Version(First1403, settings: gas));

        Assert.Equal(gas, (await _manager.GetOkAsync<RuleItem>($"{Rules}/{rule.Id}")).Versions[0].Settings);
        await AssertFieldsAsync(await _manager.PostAsync(path, Version(First1403, settings: gas with { BufferPercent = 11 })), "settings.bufferPercent: validation.out_of_range");
        await AssertFieldsAsync(await _manager.PostAsync(path, Version(First1403)), "settings: validation.required");
        Assert.Null((await AddRuleAsync(First1403)).Versions[0].Settings);
    }

    [Fact]
    public async Task A_rule_ends_by_a_decision_without_a_replacement()
    {
        var rule = await AddRuleAsync(First1404);
        var ending = (await _manager.PostOkAsync<DecisionDetails>(Decisions, new RecordDecisionRequest(Last1404, DecisionSource.Manager, "No more pool", null))).Id;

        await AssertFieldsAsync(await _manager.PostAsync($"{Rules}/{rule.Id}/end", new EndRuleRequest(Last1403, ending)), "lastDay: validation.end_before_start");
        await AssertFieldsAsync(await _manager.PostAsync($"{Rules}/{rule.Id}/end", new EndRuleRequest(Last1404, 999)), "decisionId: validation.unknown_reference");
        rule = await _manager.PostOkAsync<RuleItem>($"{Rules}/{rule.Id}/end", new EndRuleRequest(Last1404, ending));

        Assert.Equal((RuleVersionState.Ended, Last1404, ending), (rule.Versions[0].State, rule.Versions[0].EffectiveTo, rule.Versions[0].EndDecision?.Id));
        Assert.True(Assert.Single((await _manager.GetOkAsync<DecisionDetails>($"{Decisions}/{ending}")).Rules).Ended);
        Assert.False(Assert.Single((await _manager.GetOkAsync<DecisionDetails>($"{Decisions}/{_decision}")).Rules).Ended);
        var inForce = await _manager.GetOkAsync<RulesInForceResponse>(Rules + "/in-force");
        Assert.Empty(inForce.InForce);
        Assert.Equal(Last1404, Assert.Single(Assert.Single(inForce.NoLongerInForce).Earlier).EffectiveTo);
        Assert.True(await AuditedAsync(_host, "rules.rule_ended"));
    }

    [Fact]
    [Trait("AC", "R-0006.AC-2")]
    public async Task Every_member_reads_the_rules_in_force_with_their_history()
    {
        var quiet = await AddRuleAsync(First1403, name: "ساعت سکوت", nameEn: "Quiet hours");
        await _manager.PostOkAsync<RuleItem>($"{Rules}/{quiet.Id}/versions", new SaveRuleVersionRequest(_decision, First1404, null, "از 23 تا 7", "From 23:00 to 7:00", null));
        await AddVersionAsync(quiet.Id, First1406);
        await AddRuleAsync(First1406, name: "پارکینگ مهمان");
        using var resident = await ResidentAsync();

        using var response = await resident.GetAsync(Rules + "/in-force");
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var rules = await resident.GetOkAsync<RulesInForceResponse>(Rules + "/in-force");

        // The rule that has not started is not listed; its texts come in both languages, the missing one empty.
        Assert.Equal(Today, rules.Date);
        Assert.Empty(rules.NoLongerInForce);
        var rule = Assert.Single(rules.InForce);
        Assert.Equal(("ساعت سکوت", "Quiet hours", RuleCategory.NonFinancial), (rule.NameFa, rule.NameEn, rule.Category));
        Assert.Equal(("از 23 تا 7", "From 23:00 to 7:00", First1404), (rule.Current!.TextFa, rule.Current.TextEn, rule.Current.EffectiveFrom));
        Assert.Equal((First1406, null), (rule.Next!.EffectiveFrom, rule.Next.TextEn));
        Assert.Equal(Last1403, Assert.Single(rule.Earlier).EffectiveTo);

        // Of the decision, who took it and when: not its title, which is the manager's (FR-1).
        Assert.Equal(new DecisionReference(DecisionSource.BuildingMeeting, First1403), rule.Current.Decision);
        Assert.DoesNotContain("Rules meeting", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_decision_is_recorded_with_its_files_and_corrected()
    {
        var files = new List<FileItem> { await _manager.UploadOkAsync(SampleImages.Pdf(), "minutes.pdf"), await _manager.UploadOkAsync(SampleImages.Pdf("2"), "signatures.pdf") };
        var request = new RecordDecisionRequest(Today, DecisionSource.BuildingMeeting, "Autumn meeting", "17 of 24 came.", [.. files.Select(f => f.Id)]);
        await AssertFieldsAsync(await _manager.PostAsync(Decisions, request with { DecisionDate = Today.AddDays(1), Title = " " }), "decisionDate: validation.out_of_range", "title: validation.required");

        var decision = await _manager.PostOkAsync<DecisionDetails>(Decisions, request);

        Assert.Equal(files, decision.Files);
        Assert.Equal(("17 of 24 came.", false), (decision.Notes, decision.IsInUse));
        Assert.False(string.IsNullOrEmpty(decision.RecordedBy));
        Assert.Equal([(decision.Id, 2, 0), (_decision, 0, 0)], (await _manager.GetOkAsync<IReadOnlyList<DecisionItem>>(Decisions)).Select(d => (d.Id, d.FileCount, d.RuleCount)));
        await AssertFieldsAsync(await _manager.PostAsync($"{Decisions}/{decision.Id}/files", new AddDecisionFilesRequest([files[0].Id])), "fileIds: validation.unknown_reference");
        await AssertFieldsAsync(await _manager.PostAsync($"{Decisions}/{decision.Id}/files", new AddDecisionFilesRequest([])), "fileIds: validation.required");

        decision = await _manager.PostOkAsync<DecisionDetails>($"{Decisions}/{decision.Id}/update", Update("Meeting of Azar"));
        Assert.Equal(("Meeting of Azar", 2), (decision.Title, decision.Files.Count));

        // The audit tells that the notes changed, not what they say: they may name people.
        var changes = await _host.WithDbAsync(db => db.AuditEvents.Where(e => e.Action.StartsWith("rules.decision")).Select(e => e.Changes).ToListAsync());
        Assert.Contains(changes, c => c!.Contains("\"notesChanged\":true", StringComparison.Ordinal));
        Assert.DoesNotContain(changes, c => c!.Contains("17 of 24", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_files_of_a_decision_are_for_the_manager_the_auditor_and_the_administrator()
    {
        var file = await _manager.UploadOkAsync(SampleImages.Pdf(), "signatures.pdf");
        await _manager.PostOkAsync<DecisionDetails>($"{Decisions}/{_decision}/files", new AddDecisionFilesRequest([file.Id]));
        await StaffAccounts.CreateAsync(_host, "auditor", Role.Auditor);
        using var auditor = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        using var resident = await ResidentAsync();

        foreach (var reader in new[] { _manager, auditor, admin })
        {
            using var response = await reader.GetAsync($"{Building}/files/{file.Id}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal([file], (await reader.GetOkAsync<DecisionDetails>($"{Decisions}/{_decision}")).Files);
        }

        await AssertRefusedAsync(await resident.GetAsync($"{Building}/files/{file.Id}"), HttpStatusCode.NotFound, "http.not_found");
    }

    [Fact]
    public async Task Only_the_manager_changes_rules_and_members_read_only_those_in_force()
    {
        var rule = await AddRuleAsync(First1403);
        var version = $"{Rules}/{rule.Id}/versions/{rule.Versions[0].Id}";
        await StaffAccounts.CreateAsync(_host, "auditor", Role.Auditor);
        using var auditor = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        using var resident = await ResidentAsync();
        using var anonymous = _host.CreateClient();

        foreach (var (path, body) in new (string, object?)[]
        {
            (Decisions, Meeting(First1403)),
            ($"{Decisions}/{_decision}/update", Update("Other")),
            ($"{Decisions}/{_decision}/files", new AddDecisionFilesRequest([1])),
            (Rules, new AddRuleRequest("نام", null, RuleCategory.NonFinancial, Version(First1403))),
            ($"{Rules}/{rule.Id}/versions", Version(First1404)),
            (version + "/update", Version(First1403)),
            (version + "/delete", null),
            ($"{Rules}/{rule.Id}/end", new EndRuleRequest(Today, _decision)),
        })
        {
            await AssertRefusedAsync(await auditor.PostAsync(path, body), HttpStatusCode.Forbidden, "access.forbidden_role");
            await AssertRefusedAsync(await resident.PostAsync(path, body), HttpStatusCode.Forbidden, "access.forbidden_role");
            await AssertRefusedAsync(await admin.PostAsync(path, body), HttpStatusCode.Forbidden, "tenancy.building_read_only");
            await AssertRefusedAsync(await anonymous.PostAsync(path, body), HttpStatusCode.Unauthorized, "access.unauthenticated");
        }

        foreach (var path in new[] { Decisions, $"{Decisions}/{_decision}", Rules, $"{Rules}/{rule.Id}" })
        {
            Assert.All(new[] { await auditor.GetAsync(path), await admin.GetAsync(path) }, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
            await AssertRefusedAsync(await resident.GetAsync(path), HttpStatusCode.Forbidden, "access.forbidden_role");
        }

        Assert.Null((await _manager.GetOkAsync<RuleItem>($"{Rules}/{rule.Id}")).Versions[0].EffectiveTo);
    }

    [Fact]
    public async Task Two_versions_added_at_once_never_overlap()
    {
        var rule = await AddRuleAsync(First1403);
        using var second = await ManagerAsync(_host);

        var responses = await Task.WhenAll(
            _manager.PostAsync($"{Rules}/{rule.Id}/versions", Version(First1404)),
            second.PostAsync($"{Rules}/{rule.Id}/versions", Version(First1404.AddDays(1))));

        // Both only when the later start came second.
        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict, HttpStatusCode.BadRequest }));
        Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.OK);
        var versions = (await _manager.GetOkAsync<RuleItem>($"{Rules}/{rule.Id}")).Versions;
        Assert.Equal(1 + responses.Count(r => r.StatusCode == HttpStatusCode.OK), versions.Count);
        Assert.All(versions.Skip(1).Zip(versions), pair => Assert.Equal(pair.Second.EffectiveFrom.AddDays(-1), pair.First.EffectiveTo));
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task The_database_refuses_overlapping_versions_and_settings_out_of_range()
    {
        var rule = await AddRuleAsync(First1403, settings: Water);
        await AddVersionAsync(rule.Id, First1404, settings: Water);

        var overlap = await Assert.ThrowsAnyAsync<System.Data.Common.DbException>(() => _host.WithDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE "Rules"."RuleVersion" SET "EffectiveTo" = {First1404} WHERE "RuleId" = {rule.Id} AND "Number" = 1""")));
        var buffer = await Assert.ThrowsAnyAsync<System.Data.Common.DbException>(() => _host.WithDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE "Rules"."RuleVersion" SET "BufferPercent" = 11 WHERE "RuleId" = {rule.Id}""")));

        DatabaseErrors.AssertOverlap(overlap, "EX_RuleVersion_NoOverlap");
        Assert.Contains("CK_RuleVersion_BufferPercent", buffer.Message, StringComparison.Ordinal);
    }

    /// <summary>What issuing a charge will do in M3.</summary>
    private Task<int> UseAsync(long versionId, DateOnly through) => _host.WithDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
        $"""UPDATE "Rules"."RuleVersion" SET "InUseThrough" = {through} WHERE "Id" = {versionId}"""));

    private Task<RuleItem> AddRuleAsync(DateOnly from, string name = "قبض آب", string? nameEn = null, RuleSettings? settings = null) =>
        _manager.PostOkAsync<RuleItem>(Rules, new AddRuleRequest(name, nameEn, settings is null ? RuleCategory.NonFinancial : RuleCategory.Financial, Version(from, settings: settings)));

    private Task<RuleItem> AddVersionAsync(long rule, DateOnly from, RuleSettings? settings = null) =>
        _manager.PostOkAsync<RuleItem>($"{Rules}/{rule}/versions", Version(from, settings: settings));

    private SaveRuleVersionRequest Version(DateOnly from, string text = "متن قاعده", RuleSettings? settings = null) => new(_decision, from, null, text, null, settings);

    private static RecordDecisionRequest Meeting(DateOnly date) => new(date, DecisionSource.BuildingMeeting, "Rules meeting", null);

    private static UpdateDecisionRequest Update(string title) => new(First1404, DecisionSource.BuildingMeeting, title, null);

    private async Task<ApiClient> ResidentAsync()
    {
        var apartment = await ApartmentAsync(_host, "5");
        var person = await PersonAsync(_manager, "Zahra Sample", "0912 000 0601");
        await _manager.PostOkAsync<Contracts.People.CreateTenureResponse>(Building + "/people/tenures", Residency(apartment, First1404, contactId: person));
        await AccountForAsync(_host, person, "09120000601", ResidentPassword);
        var client = _host.CreateClient();
        await client.LoginAsync("09120000601", ResidentPassword);
        return client;
    }
}
