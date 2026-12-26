using System.Data.Common;
using System.Net;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.Rules;
using BuildingHub.Contracts.System;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Domain.Charges;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static BuildingHub.Integration.Tests.Charges.ChargeData;
using static BuildingHub.Integration.Tests.Ledger.LedgerData;
using static BuildingHub.Integration.Tests.People.PeopleData;
using static BuildingHub.Integration.Tests.Treasury.TreasuryData;
using ApartmentAmount = BuildingHub.Contracts.Charges.ApartmentAmount;
using ChargeBatchState = BuildingHub.Contracts.Charges.ChargeBatchState;

namespace BuildingHub.Integration.Tests.Charges;

/// <summary>Charges from the draft to the reversal, for Azar 1405 (R-0008, R-0028 FR-5 and FR-6). Runs on both engines. Synthetic
/// data only.</summary>
public sealed class ChargeTests(DatabaseFixture database) : IAsyncLifetime
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private AppHost _host = null!;
    private ApiClient _manager = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await StartAsync(database);
        _manager = await ManagerAsync(_host);
    }

    public async ValueTask DisposeAsync()
    {
        _manager.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    [Trait("AC", "R-0008.AC-1")]
    public async Task Issuing_makes_a_debt_for_each_tenure_and_one_entry()
    {
        var homes = new[] { await HomeAsync(_manager, "1"), await HomeAsync(_manager, "2"), await HomeAsync(_manager, "3") };
        var water = await CategoryAsync(_manager, "Water");
        var draft = await DraftAsync(_manager, new SaveChargeLine(water, 1_000_000, Settings: Split(SplitMethod.Equal), Note: "قبض آب"));
        Assert.Equal((ChargeBatchState.Draft, null, true), (draft.Charge.State, draft.Charge.Total, draft.Charge.WholeBuilding));
        Assert.Null(draft.Issued);

        var issued = await IssueAsync(_manager, draft.Charge.Id);

        Assert.Equal([(homes[0].Resident, 333_334), (homes[1].Resident, 333_333), (homes[2].Resident, 333_333)], issued.Issued!.Lines[0].Owed());
        Assert.Equal((ChargeBatchState.Issued, Today, Today.AddDays(10), 1_000_000), (issued.Charge.State, issued.Charge.IssueDate, issued.Charge.DueDate, issued.Charge.Total));
        Assert.Equal((1_000_000, 3), (issued.Issued.Totals.Total, issued.Issued.Totals.PayerCount));
        Assert.False(string.IsNullOrEmpty(issued.Issued.IssuedBy));
        Assert.Equal(
            [("1200", FundCode.ResidentOperating, 333_334, 0), ("1200", FundCode.ResidentOperating, 333_333, 0), ("1200", FundCode.ResidentOperating, 333_333, 0), ("4210", FundCode.ResidentOperating, 0, 1_000_000)],
            await LinesAsync(_manager, issued.Issued.JournalEntryId));
        var lines = (await _manager.GetOkAsync<JournalEntryDetails>($"{Root}/entries/{issued.Issued.JournalEntryId}")).Lines;
        Assert.Equal([("1", TenureKind.Residency), ("2", TenureKind.Residency), ("3", TenureKind.Residency)], lines.Select(l => l.Apartment).OfType<JournalLineApartment>().Select(a => (a.Label, a.TenureKind)));
        Assert.Null(lines[^1].Apartment);
        Assert.Equal(homes.Select(h => h.Resident), await DebtsAsync(debts => debts.OrderBy(d => d.Id).Select(d => d.TenureId)));
        Assert.True(await AuditedAsync(_host, "charges.draft_added") && await AuditedAsync(_host, "charges.batch_issued"));
        Assert.Equal(0, await FindingsAsync());
    }

    [Fact]
    [Trait("AC", "R-0008.AC-2")]
    public async Task The_preview_shows_shares_by_area_with_the_values_behind_them()
    {
        foreach (var (number, area) in new[] { ("1", 60m), ("2", 90m), ("3", 150m) })
        {
            await HomeAsync(_manager, number, area);
        }

        var draft = await DraftAsync(_manager, new SaveChargeLine(await CategoryAsync(_manager, "Gas"), 9_000_000, Settings: Split(SplitMethod.Area)));

        var preview = await PreviewAsync(_manager, draft.Charge.Id);

        var line = Assert.Single(preview.Lines);
        Assert.Equal([1_800_000, 2_700_000, 4_500_000], line.Shares.Select(s => s.Share));
        Assert.Equal(["1", "2", "3"], line.Shares.Select(s => s.Apartment));
        Assert.Equal([new ShareDays(FirstOfAzar, Today, 150, false)], line.Shares[2].Days);
        Assert.Equal((0.5m, null), (line.Shares[2].Weight / line.TotalWeight, line.Rule));
        Assert.Equal([new FundAmount(FundCode.ResidentOperating, 9_000_000)], preview.Totals.Funds);
        Assert.NotNull(preview.Fingerprint);
        Assert.Empty(await DebtsAsync(debts => debts.Select(d => d.Id)));
    }

    [Fact]
    [Trait("AC", "R-0008.AC-3")]
    [Trait("AC", "R-0008.AC-7")]
    public async Task An_empty_apartment_owes_no_water_and_its_owner_half_of_the_base_charge()
    {
        await HomeAsync(_manager, "1");
        await HomeAsync(_manager, "2", residents: 2);
        var empty = await HomeAsync(_manager, "3", lived: false);

        var issued = await IssueAsync(
            _manager,
            new SaveChargeLine(await CategoryAsync(_manager, "Water"), 6_000_000, Settings: Split(SplitMethod.Residents, VacancyTreatment.None)),
            new SaveChargeLine(await CategoryAsync(_manager, "Monthly charge"), 1_000_000, Settings: Split(SplitMethod.Fixed, VacancyTreatment.Percentage, 50)));

        Assert.Equal([2_000_000, 4_000_000], issued.Issued!.Lines[0].Shares.Select(s => s.Share));
        var own = Assert.Single(issued.Issued.Lines[1].Shares, s => s.ApartmentId == empty.Id);
        Assert.Equal((empty.Owner, TenureKind.Ownership, 500_000), (own.TenureId, own.TenureKind, own.Share));
        Assert.Equal(["Owner 3"], own.Payers);
        Assert.Equal([500_000], await DebtsAsync(debts => debts.Where(d => d.TenureId == empty.Owner).Select(d => d.AmountRials)));
        Assert.Contains(("1210", FundCode.ResidentOperating, 500_000, 0), await LinesAsync(_manager, issued.Issued.JournalEntryId));
    }

    [Fact]
    [Trait("AC", "R-0008.AC-4")]
    public async Task The_buffer_is_a_debt_of_its_own_to_the_shortfall_reserve()
    {
        var home = await HomeAsync(_manager, "1");

        var issued = await IssueAsync(_manager, new SaveChargeLine(await CategoryAsync(_manager, "Gas"), 1_000_000, Settings: Split(SplitMethod.Equal, buffer: 5)));

        Assert.Equal(
            [(home.Resident, ObligationKind.Charge, 1_000_000), (home.Resident, ObligationKind.Buffer, 50_000)],
            (await DebtsAsync(debts => debts.OrderBy(d => d.Id).Select(d => new { d.TenureId, d.Kind, d.AmountRials }))).Select(d => (d.TenureId, d.Kind, d.AmountRials)));
        Assert.Equal(
            [("1200", FundCode.ResidentOperating, 1_000_000, 0), ("4220", FundCode.ResidentOperating, 0, 1_000_000), ("1200", FundCode.ShortfallCoverage, 50_000, 0), ("4500", FundCode.ShortfallCoverage, 0, 50_000)],
            await LinesAsync(_manager, issued.Issued!.JournalEntryId));
        Assert.Equal(1_050_000, issued.Charge.Total);
    }

    [Fact]
    [Trait("AC", "R-0008.AC-5")]
    public async Task Residents_who_change_on_day_11_owe_10_and_20_days()
    {
        var home = await HomeAsync(_manager, "1", lived: false);
        var outgoing = await TenureAsync(_manager, Residency(home.Id, First1403, FirstOfAzar.AddDays(9)));
        var incoming = await TenureAsync(_manager, Residency(home.Id, FirstOfAzar.AddDays(10)));

        var issued = await IssueAsync(_manager, new SaveChargeLine(await CategoryAsync(_manager, "Monthly charge"), 3_000_000, Settings: Split(SplitMethod.Fixed)));

        Assert.Equal([(outgoing, 1_000_000), (incoming, 2_000_000)], issued.Issued!.Lines[0].Owed());
        Assert.Equal([1_000_000], await DebtsAsync(debts => debts.Where(d => d.TenureId == outgoing).Select(d => d.AmountRials)));
    }

    [Fact]
    [Trait("AC", "R-0008.AC-6")]
    public async Task A_charge_is_reversed_as_a_whole_unless_it_has_payments()
    {
        var home = await HomeAsync(_manager, "1");
        await HomeAsync(_manager, "2");
        var issued = await IssueAsync(_manager, new SaveChargeLine(await CategoryAsync(_manager, "Water"), 1_000_000, Settings: Split(SplitMethod.Equal)));
        var path = $"{Batches}/{issued.Charge.Id}/reverse";
        var reverse = new ReverseRecordRequest(Today, "Wrong bill");

        // Payments come in M4, so the test pays one debt itself.
        await PayAsync(100);
        using (var refused = await _manager.PostAsync(path, reverse, idempotencyKey: Guid.NewGuid()))
        {
            var problem = await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Conflict, "charges.batch_has_payments");
            Assert.Equal(["1"], problem.GetProperty("apartments").EnumerateArray().Select(a => a.GetString()));
        }

        Assert.Equal(ChargeBatchState.Issued, (await GetAsync(issued.Charge.Id)).Charge.State);
        await PayAsync(0);
        await AssertFieldsAsync(await _manager.PostAsync(path, reverse with { Reason = " " }, idempotencyKey: Guid.NewGuid()), "reason: validation.required");

        var key = Guid.NewGuid();
        var reversed = await _manager.PostOkAsync<ChargeDetails>(path, reverse, key);

        Assert.Equal((ChargeBatchState.Reversed, "Wrong bill"), (reversed.Charge.State, reversed.Issued!.Reversal?.Reason));
        Assert.Equal(1_000_000, reversed.Issued.Totals.Total);
        Assert.Equal([true, true], await DebtsAsync(debts => debts.Select(d => d.IsCancelled)));
        Assert.Equal(reversed.Issued.Reversal, (await _manager.PostOkAsync<ChargeDetails>(path, reverse, key)).Issued!.Reversal);
        await AssertRefusedAsync(await _manager.PostAsync(path, reverse, idempotencyKey: Guid.NewGuid()), HttpStatusCode.Conflict, "ledger.already_reversed");
        Assert.Equal(0, await FindingsAsync());
        Assert.True(await AuditedAsync(_host, "charges.batch_reversed"));

        Task<int> PayAsync(long rials) => _host.WithDbAsync(db => db.Database.ExecuteSqlAsync(
            $"""UPDATE "Charges"."Obligation" SET "PaidAmount" = {rials} WHERE "TenureId" = {home.Resident}""", _token));
    }

    [Fact]
    [Trait("AC", "R-0008.AC-8")]
    public async Task A_resident_who_is_away_owes_the_base_charge()
    {
        var home = await HomeAsync(_manager, "1");
        await _manager.PostOkAsync<VacancyItem>(PeopleRoot + "/vacancies", new CreateVacancyRequest(home.Id, FirstOfAzar, Today, null));

        var issued = await IssueAsync(_manager, new SaveChargeLine(await CategoryAsync(_manager, "Monthly charge"), 1_000_000, Settings: Split(SplitMethod.Fixed)));

        Assert.Equal([(home.Resident, 1_000_000)], issued.Issued!.Lines[0].Owed());
        Assert.True(Assert.Single(issued.Issued.Lines[0].Shares[0].Days).IsVacant);
    }

    [Fact]
    [Trait("AC", "R-0028.AC-3")]
    [Trait("AC", "R-0028.AC-5")]
    public async Task A_charge_for_a_block_is_owed_by_its_apartments_which_then_stay_in_it()
    {
        var homes = new List<Home>();
        foreach (var number in new[] { "1", "2", "3", "4", "5" })
        {
            homes.Add(await HomeAsync(_manager, number));
        }

        var blocks = await _manager.PostOkAsync<IReadOnlyList<BlockItem>>(BuildingRoot + "/blocks/divide", new DivideBuildingRequest("A", "B", [.. homes.Skip(2).Select(h => h.Id)]));
        var (a, b) = (blocks[0].Id, blocks[1].Id);
        var move = $"{BuildingRoot}/apartments/{homes[0].Id}/move";
        await _manager.PostOkAsync<ApartmentDetails>(move, new MoveApartmentRequest(b, "9"));
        await _manager.PostOkAsync<ApartmentDetails>(move, new MoveApartmentRequest(a, "1"));

        var issued = await IssueAsync(_manager, new SaveChargeLine(await CategoryAsync(_manager, "Major repairs"), 10_000_000, Settings: Split(SplitMethod.Equal), BlockId: a));

        Assert.Equal([(homes[0].Owner, 5_000_000), (homes[1].Owner, 5_000_000)], issued.Issued!.Lines[0].Owed());
        Assert.Equal((false, "A"), (issued.Charge.WholeBuilding, Assert.Single(issued.Charge.Blocks).Name));
        Assert.Equal(
            [("1210", FundCode.Owner, 5_000_000, 0), ("1210", FundCode.Owner, 5_000_000, 0), ("4300", FundCode.Owner, 0, 10_000_000)], await LinesAsync(_manager, issued.Issued.JournalEntryId));
        Assert.Contains((await MoneyAsync(_manager)).Blocks, m => m.Block.Id == a && m.Fund == FundCode.Owner && m is { Charged: 10_000_000, Collected: 0 });

        await AssertRefusedAsync(await _manager.PostAsync(move, new MoveApartmentRequest(b, "9")), HttpStatusCode.Conflict, "building.apartment_block_in_use");
        await _manager.PostOkAsync<ApartmentDetails>(move, new MoveApartmentRequest(a, "10"));
        await _manager.PostOkAsync<ApartmentDetails>($"{BuildingRoot}/apartments/{homes[2].Id}/move", new MoveApartmentRequest(a, "3"));

        // A line for a block names that block's apartments and follows no rule of another block.
        await AssertFieldsAsync(
            await _manager.PostAsync(Batches, Azar(new SaveChargeLine(await CategoryAsync(_manager), 1, Settings: Split(SplitMethod.Equal), BlockId: b, ExemptApartmentIds: [homes[0].Id]))),
            "lines[0].exemptApartmentIds: validation.unknown_reference");
    }

    [Fact]
    public async Task A_block_with_charges_is_not_removed_and_keeps_its_apartments_when_the_building_is_divided_again()
    {
        var (one, two) = (await HomeAsync(_manager, "1"), await HomeAsync(_manager, "2"));
        const string Blocks = BuildingRoot + "/blocks";
        var blocks = await _manager.PostOkAsync<IReadOnlyList<BlockItem>>(Blocks + "/divide", new DivideBuildingRequest("A", "B", [two.Id]));
        var (a, b) = (blocks[0].Id, blocks[1].Id);
        var line = new SaveChargeLine(await CategoryAsync(_manager), 1_000_000, Settings: Split(SplitMethod.Equal), BlockId: a);
        await IssueAsync(_manager, line);
        await _manager.PostOkAsync<ApartmentDetails>($"{BuildingRoot}/apartments/{two.Id}/move", new MoveApartmentRequest(a, "2"));
        var draft = (await DraftAsync(_manager, line with { BlockId = b })).Charge.Id;

        await AssertRefusedAsync(await _manager.PostAsync($"{Blocks}/{b}/delete", null), HttpStatusCode.Conflict, "building.block_in_use");
        await _manager.PostOkAsync<ChargeItem>($"{Batches}/{draft}/delete", null);
        Assert.Empty(await _manager.PostOkAsync<IReadOnlyList<BlockItem>>($"{Blocks}/{b}/delete", null));

        using (var refused = await _manager.PostAsync(Blocks + "/divide", new DivideBuildingRequest("A", "C", [one.Id, two.Id])))
        {
            var problem = await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Conflict, "building.apartment_block_in_use");
            Assert.Equal("1", Assert.Single(problem.GetProperty("apartments").EnumerateArray()).GetString());
        }

        Assert.Equal(2, (await _manager.PostOkAsync<IReadOnlyList<BlockItem>>(Blocks + "/divide", new DivideBuildingRequest("A", "C", [two.Id]))).Count);
    }

    [Fact]
    [Trait("AC", "R-0006.AC-1")]
    public async Task A_line_follows_the_version_in_force_at_the_end_of_the_period_and_fixes_it()
    {
        await HomeAsync(_manager, "1");
        var rule = await RuleAsync(First1403, Split(SplitMethod.Equal, buffer: 1));
        var path = $"{BuildingRoot}/rules/{rule.Id}/versions";
        var later = Version(rule, FirstOfAzar.AddDays(5), Split(SplitMethod.Fixed, buffer: 2));
        rule = await _manager.PostOkAsync<RuleItem>(path, later);
        var draft = await DraftAsync(_manager, new SaveChargeLine(await CategoryAsync(_manager, "Water"), 1_000_000, RuleId: rule.Id));
        Assert.Equal((null, null), (draft.Lines[0].Settings, draft.Lines[0].Rule!.VersionId));

        var issued = await IssueAsync(_manager, draft.Charge.Id);

        Assert.Equal((later.Settings, 2), (issued.Lines[0].Settings, issued.Lines[0].Rule!.VersionNumber));
        Assert.Equal(1_020_000, issued.Charge.Total);
        var version = rule.Versions.Single(v => v.Number == 2).Id;
        await AssertRefusedAsync(await _manager.PostAsync($"{path}/{version}/update", later), HttpStatusCode.Conflict, "rules.version_in_use");
        await AssertRefusedAsync(await _manager.PostAsync($"{path}/{version}/delete", null), HttpStatusCode.Conflict, "rules.version_in_use");
        Assert.Equal(Today, (await _manager.GetOkAsync<RuleItem>($"{BuildingRoot}/rules/{rule.Id}")).Versions[0].InUseThrough);
    }

    [Fact]
    public async Task A_rule_a_draft_follows_is_not_removed_and_is_needed_on_the_last_day()
    {
        await HomeAsync(_manager, "1");
        var water = await CategoryAsync(_manager, "Water");
        var rule = await RuleAsync(Today.AddDays(1), Split(SplitMethod.Equal));
        var list = await RuleAsync(First1403, Split(SplitMethod.ManualList));
        var draft = await DraftAsync(_manager, new(water, 1_000_000, RuleId: rule.Id), new(water, 1_000_000, RuleId: list.Id));

        var preview = await PreviewAsync(_manager, draft.Charge.Id);

        Assert.Null(preview.Fingerprint);
        Assert.Equal([(0, "charges.rule_not_in_force"), (1, "charges.amount_missing")], preview.Problems.Select(p => (p.Line!.Value, p.Code)));
        await AssertRefusedAsync(
            await _manager.PostAsync($"{BuildingRoot}/rules/{rule.Id}/versions/{rule.Versions[0].Id}/delete", null), HttpStatusCode.Conflict, "rules.rule_in_use");
    }

    [Fact]
    public async Task Issuing_is_refused_without_a_payer_and_names_the_apartments()
    {
        await HomeAsync(_manager, "1");
        await ApartmentAsync(_host, "2");
        var draft = await DraftAsync(_manager, new SaveChargeLine(await CategoryAsync(_manager, "Monthly charge"), 1_000_000, Settings: Split(SplitMethod.Fixed)));

        var preview = await PreviewAsync(_manager, draft.Charge.Id);
        using var refused = await _manager.PostAsync($"{Batches}/{draft.Charge.Id}/issue", new IssueChargeRequest("", Today), idempotencyKey: Guid.NewGuid());

        Assert.Equal(("charges.no_payer", "2", FirstOfAzar, Today), Assert.Single(preview.Problems.Select(p => (p.Code, p.Apartment, p.From!.Value, p.To!.Value))));
        var error = Assert.Single((await ApiClient.AssertProblemAsync(refused, HttpStatusCode.BadRequest, "validation.invalid_request")).GetProperty("errors").EnumerateArray());
        Assert.Equal(("lines[0]", "charges.no_payer", "2"), (error.GetProperty("field").GetString(), error.GetProperty("code").GetString(), error.GetProperty("apartments")[0].GetString()));
        Assert.Equal(ChargeBatchState.Draft, (await GetAsync(draft.Charge.Id)).Charge.State);
    }

    [Fact]
    public async Task What_changed_after_the_preview_is_not_issued()
    {
        var home = await HomeAsync(_manager, "1");
        await HomeAsync(_manager, "2");
        var draft = await DraftAsync(_manager, new SaveChargeLine(await CategoryAsync(_manager, "Gas"), 1_000_000, Settings: Split(SplitMethod.Area)));
        var issue = $"{Batches}/{draft.Charge.Id}/issue";
        var seen = await PreviewAsync(_manager, draft.Charge.Id);
        await _manager.PostOkAsync<ApartmentDetails>($"{BuildingRoot}/apartments/{home.Id}/attributes", new SetApartmentAttributesRequest(100, 1, 0, 1m, First1405));

        await AssertRefusedAsync(await _manager.PostAsync(issue, new IssueChargeRequest(seen.Fingerprint, Today), idempotencyKey: Guid.NewGuid()), HttpStatusCode.Conflict, "charges.preview_outdated");

        var now = await PreviewAsync(_manager, draft.Charge.Id);
        Assert.Equal([555_556, 444_444], now.Lines[0].Shares.Select(s => s.Share));
        await AssertFieldsAsync(await _manager.PostAsync(issue, new IssueChargeRequest(now.Fingerprint, Today.AddDays(1)), idempotencyKey: Guid.NewGuid()), "issueDate: validation.out_of_range");
        await AssertRefusedAsync(await _manager.PostAsync(issue, new IssueChargeRequest(now.Fingerprint, Today)), HttpStatusCode.BadRequest, "idempotency.key_required");
        var key = Guid.NewGuid();
        var request = new IssueChargeRequest(now.Fingerprint, Today, Today.AddDays(3));
        var issued = await _manager.PostOkAsync<ChargeDetails>(issue, request, key);
        var again = await _manager.PostOkAsync<ChargeDetails>(issue, request, key);

        Assert.Equal((Today.AddDays(3), issued.Issued!.JournalEntryId), (issued.Charge.DueDate, again.Issued!.JournalEntryId));
        await AssertRefusedAsync(await _manager.PostAsync(issue, request, idempotencyKey: Guid.NewGuid()), HttpStatusCode.Conflict, "charges.batch_issued");

        // Corrections made afterwards do not change what was issued (FR-8).
        await _manager.PostOkAsync<ApartmentDetails>($"{BuildingRoot}/apartments/{home.Id}/attributes", new SetApartmentAttributesRequest(300, 1, 0, 1m, First1405));
        Assert.Equal((555_556, 100m), ((await GetAsync(issued.Charge.Id)).Issued!.Lines[0].Shares[0].Share, (await GetAsync(issued.Charge.Id)).Issued!.Lines[0].Shares[0].Days[0].Value));
    }

    [Fact]
    public async Task Two_issues_at_once_make_one_charge()
    {
        await HomeAsync(_manager, "1");
        using var second = await ManagerAsync(_host);
        var draft = await DraftAsync(_manager, new SaveChargeLine(await CategoryAsync(_manager, "Water"), 1_000_000, Settings: Split(SplitMethod.Equal)));
        var request = new IssueChargeRequest((await PreviewAsync(_manager, draft.Charge.Id)).Fingerprint, Today);

        var responses = await Task.WhenAll(new[] { _manager, second }.Select(c => c.PostAsync($"{Batches}/{draft.Charge.Id}/issue", request, idempotencyKey: Guid.NewGuid())));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order());
        Assert.Single(await DebtsAsync(debts => debts.Select(d => d.Id)));
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task A_draft_is_changed_and_deleted_and_an_issued_charge_is_not()
    {
        var home = await HomeAsync(_manager, "1");
        var other = await HomeAsync(_manager, "2");
        var gas = await CategoryAsync(_manager, "Gas");
        var list = new SaveChargeLine(gas, Settings: Split(SplitMethod.ManualList), ApartmentAmounts: [new ApartmentAmount(home.Id, 700)], Note: "Heater");
        var draft = await DraftAsync(_manager, new(gas, 1_000_000, Settings: Split(SplitMethod.Equal), ExemptApartmentIds: [other.Id]), list);
        var path = $"{Batches}/{draft.Charge.Id}";
        Assert.Equal([other.Id], draft.Lines[0].ExemptApartmentIds);
        Assert.Equal([(other.Id, NoShareReason.Exempt)], (await PreviewAsync(_manager, draft.Charge.Id)).Lines[0].WithoutShare.Select(w => (w.ApartmentId, w.Reason)));

        await AssertFieldsAsync(
            await _manager.PostAsync(path + "/update", new SaveChargeRequest(" ", Today, FirstOfAzar, [new SaveChargeLine(999_999), list with { ApartmentAmounts = [new ApartmentAmount(999_999, 0)] }])),
            "name: validation.required",
            "to: validation.end_before_start",
            "lines[0].settings: validation.required",
            "lines[0].amount: validation.required",
            "lines[0].categoryId: validation.unknown_reference",
            "lines[1].apartmentAmounts[0].amount: validation.must_be_positive",
            "lines[1].apartmentAmounts: validation.unknown_reference");
        var changed = await _manager.PostOkAsync<ChargeDetails>(path + "/update", new SaveChargeRequest("Gas of Azar", FirstOfAzar, Today, [list]));

        Assert.Equal(("Gas of Azar", "Heater"), (changed.Charge.Name, Assert.Single(changed.Lines).Note));
        Assert.Equal([new ApartmentAmount(home.Id, 700)], changed.Lines[0].ApartmentAmounts);
        Assert.Equal(1, await _host.WithDbAsync(db => db.ChargeLines.CountAsync(_token)));
        await AssertRefusedAsync(await _manager.PostAsync(path + "/reverse", new ReverseRecordRequest(Today, "No"), idempotencyKey: Guid.NewGuid()), HttpStatusCode.Conflict, "charges.batch_not_issued");

        await IssueAsync(_manager, draft.Charge.Id);
        await AssertRefusedAsync(await _manager.PostAsync(path + "/update", Azar(list)), HttpStatusCode.Conflict, "charges.batch_issued");
        await AssertRefusedAsync(await _manager.PostAsync(path + "/delete", null), HttpStatusCode.Conflict, "charges.batch_issued");
        await AssertRefusedAsync(await _manager.GetAsync(path + "/preview"), HttpStatusCode.Conflict, "charges.batch_issued");

        var empty = await DraftAsync(_manager);
        Assert.Equal(["validation.required"], (await PreviewAsync(_manager, empty.Charge.Id)).Problems.Select(p => p.Code));
        var huge = new SaveChargeLine(gas, 1_000_000_000_000_000, Settings: Split(SplitMethod.Fixed));
        var tooMuch = await DraftAsync(_manager, huge, huge);
        Assert.Equal(["validation.out_of_range"], (await PreviewAsync(_manager, tooMuch.Charge.Id)).Problems.Select(p => p.Code));
        await _manager.PostOkAsync<ChargeItem>($"{Batches}/{empty.Charge.Id}/delete", null);
        await AssertRefusedAsync(await _manager.GetAsync($"{Batches}/{empty.Charge.Id}"), HttpStatusCode.NotFound, "http.not_found");
        Assert.True(await AuditedAsync(_host, "charges.draft_changed") && await AuditedAsync(_host, "charges.draft_deleted"));
    }

    [Fact]
    public async Task Charges_are_listed_by_state_year_and_scope()
    {
        await HomeAsync(_manager, "1");
        var line = new SaveChargeLine(await CategoryAsync(_manager, "Water"), 1_000_000, Settings: Split(SplitMethod.Equal));
        var issued = (await IssueAsync(_manager, line)).Charge.Id;
        var draft = (await _manager.PostOkAsync<ChargeDetails>(Batches, new SaveChargeRequest("Old", First1404, Last1404, [line]))).Charge.Id;

        Assert.Equal([draft, issued], await ListAsync(""));
        Assert.Equal([issued, draft], await ListAsync("sort=period&dir=desc"));
        Assert.Equal([issued], await ListAsync("state=Issued"));
        Assert.Equal([issued], await ListAsync($"fiscalYearId={await YearIdAsync(_manager, "1405")}"));
        Assert.Equal([draft, issued], await ListAsync("wholeBuilding=true"));
        Assert.Empty(await ListAsync("blockId=999999"));

        async Task<IEnumerable<long>> ListAsync(string query) => (await _manager.GetOkAsync<PagedList<ChargeItem>>($"{Batches}?{query}")).Items.Select(i => i.Id);
    }

    [Fact]
    public async Task A_charge_uses_its_category_and_recovers_no_reversed_expense()
    {
        await HomeAsync(_manager, "1");
        var categories = await _manager.GetOkAsync<IReadOnlyList<CostCategoryItem>>(Categories);
        var gas = categories.Single(c => c.NameEn == "Gas");
        var bankFees = categories.Single(c => c.NameEn == "Bank fees").Id;
        await AssertFieldsAsync(await _manager.PostAsync(Batches, Azar(new SaveChargeLine(bankFees, 1, Settings: Split(SplitMethod.Equal)))), "lines[0].categoryId: charges.category_not_offered");
        var change = new SaveCostCategoryRequest(gas.NameFa, gas.NameEn, gas.Payer, FundCode.Reserve, gas.IncomeAccount!.Id, gas.ExpenseAccount!.Id, gas.Vacancy);
        var expense = (await RecordAsync(_manager, await NewExpenseAsync(_manager, 1_000_000))).Expense.Id;
        var line = new SaveChargeLine(gas.Id, 1_000_000, Settings: Split(SplitMethod.Equal), ExpenseId: expense);
        var draft = (await DraftAsync(_manager, line)).Charge.Id;

        // A draft takes the category as it is; an issued charge fixes it.
        await _manager.PostOkAsync<IReadOnlyList<CostCategoryItem>>($"{Categories}/{gas.Id}/update", change);
        await IssueAsync(_manager, draft);
        await AssertRefusedAsync(await _manager.PostAsync($"{Categories}/{gas.Id}/update", change with { Fund = FundCode.Owner }), HttpStatusCode.Conflict, "charges.category_in_use");
        Assert.True((await _manager.GetOkAsync<IReadOnlyList<CostCategoryItem>>(Categories)).Single(c => c.Id == gas.Id).IsInUse);

        var second = (await DraftAsync(_manager, line)).Charge.Id;
        await _manager.PostOkAsync<ExpenseDetails>($"{ExpensesPath}/{expense}/reverse", new ReverseRecordRequest(Today, "Wrong"), Guid.NewGuid());
        Assert.Equal(["charges.expense_reversed"], (await PreviewAsync(_manager, second)).Problems.Select(p => p.Code));
    }

    [Fact]
    public async Task The_due_date_follows_the_building_settings()
    {
        await HomeAsync(_manager, "1");
        var settings = new UpdateBuildingSettingsRequest("Sample Tower", null, null, First1403, CurrencyUnit.Irt, DigitStyle.Western, ChargeDueDays: 5);
        Assert.Equal(10, (await _manager.GetOkAsync<BuildingResponse>(BuildingRoot)).ChargeDueDays);
        await AssertFieldsAsync(await _manager.PostAsync(BuildingRoot + "/settings", settings with { ChargeDueDays = 366 }), "chargeDueDays: validation.out_of_range");
        Assert.Equal(5, (await _manager.PostOkAsync<BuildingResponse>(BuildingRoot + "/settings", settings)).ChargeDueDays);
        Assert.Equal(5, (await _manager.PostOkAsync<BuildingResponse>(BuildingRoot + "/settings", settings with { ChargeDueDays = null })).ChargeDueDays);

        var issued = await IssueAsync(_manager, new SaveChargeLine(await CategoryAsync(_manager, "Water"), 1_000_000, Settings: Split(SplitMethod.Equal)));

        Assert.Equal(Today.AddDays(5), issued.Charge.DueDate);
    }

    [Fact]
    public async Task Issued_shares_never_change_and_debts_that_differ_from_the_ledger_are_found()
    {
        await HomeAsync(_manager, "1");
        await IssueAsync(_manager, new SaveChargeLine(await CategoryAsync(_manager, "Water"), 1_000_000, Settings: Split(SplitMethod.Equal)));

        await Assert.ThrowsAnyAsync<DbException>(() => ExecuteAsync("""UPDATE "Charges"."ChargeLineShare" SET "Share" = 1"""));
        await Assert.ThrowsAnyAsync<DbException>(() => ExecuteAsync("""DELETE FROM "Charges"."ChargeLineShare" WHERE "Share" > 0"""));
        await Assert.ThrowsAnyAsync<DbException>(() => ExecuteAsync("""UPDATE "Charges"."Obligation" SET "PaidAmount" = "Amount" + 1"""));

        await ExecuteAsync("""UPDATE "Charges"."Obligation" SET "Amount" = 999999""");
        Assert.Equal(1, await FindingsAsync());
        await ExecuteAsync("""UPDATE "Charges"."Obligation" SET "Amount" = 1000000""");

        Task<int> ExecuteAsync(string sql) => _host.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(sql, _token));
    }

    private Task<ChargeDetails> GetAsync(long id) => _manager.GetOkAsync<ChargeDetails>($"{Batches}/{id}");

    private Task<List<T>> DebtsAsync<T>(Func<IQueryable<Obligation>, IQueryable<T>> query) => _host.WithDbAsync(db => query(db.Obligations.AsNoTracking()).ToListAsync(_token));

    /// <summary>The buildings the nightly job finds something wrong with.</summary>
    private async Task<int> FindingsAsync()
    {
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        return (await admin.PostOkAsync<JobRunItem>("system/jobs/LedgerConsistency/run", null)).Failed;
    }

    private async Task<RuleItem> RuleAsync(DateOnly from, RuleSettings settings)
    {
        var decision = (await _manager.PostOkAsync<DecisionDetails>(BuildingRoot + "/decisions", new RecordDecisionRequest(First1403, DecisionSource.BuildingMeeting, "Meeting", null))).Id;
        return await _manager.PostOkAsync<RuleItem>(BuildingRoot + "/rules", new AddRuleRequest("قبض آب", null, RuleCategory.Financial, new SaveRuleVersionRequest(decision, from, null, "متن", null, settings)));
    }

    private static SaveRuleVersionRequest Version(RuleItem rule, DateOnly from, RuleSettings settings) => new(rule.Versions[0].Decision.Id, from, null, "متن", null, settings);
}
