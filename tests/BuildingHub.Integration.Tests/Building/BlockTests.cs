using System.Data.Common;
using System.Net;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.Rules;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static BuildingHub.Integration.Tests.Ledger.LedgerData;

namespace BuildingHub.Integration.Tests.Building;

/// <summary>Blocks as a label on apartments, rules and journal lines (R-0028 FR-1 to FR-9, ADR 0023). Who may change
/// them is in <see cref="BuildingAccessTests"/>. Synthetic data only.</summary>
public sealed class BlockTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Building = "buildings/sample-tower";
    private const string Blocks = Building + "/blocks";
    private const string Apartments = Building + "/apartments";
    private const string Entries = Root + "/entries";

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
    [Trait("AC", "R-0028.AC-1")]
    public async Task A_building_with_one_block_never_mentions_it()
    {
        var apartment = await CreateAsync("5");
        var entry = await PostAsync(_manager, Expense(Today, 100));

        Assert.Null(apartment.Apartment.Block);
        Assert.Equal("5", apartment.Apartment.Label);
        Assert.Empty((await _manager.GetOkAsync<BuildingResponse>(Building)).Blocks!);
        Assert.Empty(await _manager.GetOkAsync<IReadOnlyList<BlockItem>>(Blocks));
        Assert.All(entry.Lines, l => Assert.Null(l.Block));
        Assert.Equal(1, await _host.WithDbAsync(db => db.Blocks.CountAsync(b => b.Name == null)));

        await AssertRefusedAsync(await _manager.PostAsync(Blocks, new SaveBlockRequest("C")), HttpStatusCode.Conflict, "building.not_divided");
        var only = await _host.WithDbAsync(db => db.Blocks.Select(b => b.Id).SingleAsync());
        await AssertRefusedAsync(await _manager.PostAsync($"{Blocks}/{only}/delete", null), HttpStatusCode.Conflict, "building.not_divided");
    }

    [Fact]
    public async Task Dividing_names_the_first_block_and_moves_the_chosen_apartments()
    {
        var (one, two) = (await CreateAsync("1"), await CreateAsync("2", area: 70));

        await AssertFieldsAsync(await DivideRawAsync("", new string('B', 21)), "firstName: validation.required", "secondName: validation.too_long");
        await AssertFieldsAsync(await DivideRawAsync("a", "A"), "secondName: building.block_name_taken");
        await AssertFieldsAsync(await DivideRawAsync("A", "B", 999_999), "secondBlockApartmentIds: validation.unknown_reference");
        Assert.Empty(await _manager.GetOkAsync<IReadOnlyList<BlockItem>>(Blocks));

        var blocks = await DivideAsync(two.Apartment.Id);

        Assert.Equal([("A", 1, 80m), ("B", 1, 70m)], blocks.Select(b => (b.Name, b.ApartmentCount, b.TotalArea)));
        Assert.Equal(blocks.Select(b => (b.Id, b.Name)), (await _manager.GetOkAsync<BuildingResponse>(Building)).Blocks!.Select(b => (b.Id, b.Name)));
        Assert.Equal("A-1", (await _manager.GetOkAsync<ApartmentDetails>($"{Apartments}/{one.Apartment.Id}")).Apartment.Label);
        Assert.Equal(["A-1", "B-2"], await LabelsAsync("sort=number"));
        Assert.Equal(["B-2"], await LabelsAsync($"blockId={blocks[1].Id}"));
        await AssertRefusedAsync(await DivideRawAsync("C", "D"), HttpStatusCode.Conflict, "building.already_divided");
        Assert.True(await AuditedAsync(_host, "building.divided"));
    }

    [Fact]
    [Trait("AC", "R-0028.AC-2")]
    public async Task Two_blocks_may_each_have_an_apartment_with_the_same_number()
    {
        await CreateAsync("5");
        var blocks = await DivideAsync();
        var (a, b) = (blocks[0].Id, blocks[1].Id);

        var second = await CreateAsync("5", b);

        Assert.Equal("B-5", second.Apartment.Label);
        await AssertRefusedAsync(await _manager.PostAsync(Apartments, Apartment("5", b)), HttpStatusCode.Conflict, "building.apartment_number_taken");
        await AssertRefusedAsync(await MoveRawAsync(second, a, "5"), HttpStatusCode.Conflict, "building.apartment_number_taken");
        await AssertFieldsAsync(await _manager.PostAsync(Apartments, Apartment("6", null)), "blockId: validation.required");
        await AssertFieldsAsync(await _manager.PostAsync(Apartments, Apartment("6", 999_999)), "blockId: validation.unknown_reference");
        await AssertFieldsAsync(await MoveRawAsync(second, 999_999, ""), "blockId: validation.unknown_reference", "number: validation.required");

        var moved = await _manager.PostOkAsync<ApartmentDetails>($"{Apartments}/{second.Apartment.Id}/move", new MoveApartmentRequest(a, "6"));

        Assert.Equal(("A-6", 4), (moved.Apartment.Label, moved.History.Count));
        Assert.Equal(["A-5", "A-6"], await LabelsAsync("sort=number"));
        Assert.True(await AuditedAsync(_host, "building.apartment_moved"));
    }

    [Fact]
    public async Task Blocks_are_added_renamed_ordered_and_removed_while_unused()
    {
        await CreateAsync("1");
        var (a, b) = await DividedAsync();
        await CreateAsync("1", b);
        await AssertFieldsAsync(await _manager.PostAsync(Blocks, new SaveBlockRequest("b")), "name: building.block_name_taken");
        await AssertFieldsAsync(await _manager.PostAsync($"{Blocks}/{b}/rename", new SaveBlockRequest("A")), "name: building.block_name_taken");
        var c = (await ChangeAsync("", new SaveBlockRequest("C")))[2].Id;

        Assert.Equal(["A", "North", "C"], (await ChangeAsync($"/{b}/rename", new SaveBlockRequest("North"))).Select(x => x.Name));
        await AssertFieldsAsync(await _manager.PostAsync(Blocks + "/order", new OrderBlocksRequest([b, a])), "blockIds: validation.unknown_reference");
        await AssertFieldsAsync(await _manager.PostAsync(Blocks + "/order", new OrderBlocksRequest([b, a, a])), "blockIds: validation.unknown_reference");
        Assert.Equal([c, b, a], (await ChangeAsync("/order", new OrderBlocksRequest([c, b, a]))).Select(x => x.Id));
        Assert.Equal(["North-1", "A-1"], await LabelsAsync("sort=number"));
        Assert.Equal(["North-1", "A-1"], await LabelsAsync("sort=number&dir=desc"));

        await AssertRefusedAsync(await _manager.PostAsync($"{Blocks}/{b}/delete", null), HttpStatusCode.Conflict, "building.block_in_use");
        await AssertRefusedAsync(await _manager.PostAsync($"{Blocks}/999999/delete", null), HttpStatusCode.NotFound, "http.not_found");
        Assert.Equal(["North", "A"], (await ChangeAsync($"/{c}/delete", null)).Select(x => x.Name));
        foreach (var action in new[] { "block_added", "block_renamed", "blocks_ordered", "block_removed" })
        {
            Assert.True(await AuditedAsync(_host, "building." + action), action);
        }
    }

    [Fact]
    [Trait("AC", "R-0028.AC-1")]
    public async Task Removing_the_second_block_hides_blocks_again()
    {
        await CreateAsync("5");
        var (_, b) = await DividedAsync();

        Assert.Empty(await ChangeAsync($"/{b}/delete", null));

        Assert.Equal(["5"], await LabelsAsync("sort=number"));
        Assert.Equal("6", (await CreateAsync("6")).Apartment.Label);
    }

    [Fact]
    public async Task A_rule_of_one_block_names_it_and_keeps_the_block()
    {
        var (_, b) = await DividedAsync();
        var decision = await _manager.PostOkAsync<DecisionDetails>(
            Building + "/decisions", new RecordDecisionRequest(First1405, DecisionSource.BuildingMeeting, "Rules meeting", null));
        AddRuleRequest Rule(long? block) => new("آسانسور", "Lift", RuleCategory.NonFinancial, new SaveRuleVersionRequest(decision.Id, First1405, null, "متن", null, null), block);

        await AssertFieldsAsync(await _manager.PostAsync(Building + "/rules", Rule(999_999)), "blockId: validation.unknown_reference");
        var ofBlock = await _manager.PostOkAsync<RuleItem>(Building + "/rules", Rule(b));
        var ofBuilding = await _manager.PostOkAsync<RuleItem>(Building + "/rules", Rule(null));

        Assert.Equal(("B", (BlockReference?)null), (ofBlock.Block!.Name, ofBuilding.Block));
        await AssertRefusedAsync(await _manager.PostAsync($"{Blocks}/{b}/delete", null), HttpStatusCode.Conflict, "building.block_in_use");
    }

    [Fact]
    public async Task Journal_lines_carry_the_block_and_a_reversal_copies_it()
    {
        var before = await PostAsync(_manager, Expense(First1405, 10));
        var (a, b) = await DividedAsync();
        await AssertFieldsAsync(
            await _manager.PostAsync(Entries, OfBlocks(30, 999_999, null), idempotencyKey: Guid.NewGuid()), "lines[0].blockId: validation.unknown_reference");
        var ofB = await PostAsync(_manager, OfBlocks(20, b, null));
        await PostAsync(_manager, OfBlocks(30, a, a));

        Assert.Equal(["B", null], ofB.Lines.Select(l => l.Block?.Name));
        // Records made before the building was divided stay records of the whole building (FR-8).
        Assert.All((await _manager.GetOkAsync<JournalEntryDetails>($"{Entries}/{before.Id}")).Lines, l => Assert.Null(l.Block));

        Assert.Equal([20L], await AmountsAsync($"blockId={b}"));
        Assert.Empty(await AmountsAsync($"blockId={b}&account=1100"));
        Assert.Equal([10L, 20L], (await AmountsAsync("wholeBuilding=true")).Order());

        var reversal = await _manager.PostOkAsync<JournalEntryDetails>($"{Entries}/{ofB.Id}/reverse", new ReverseEntryRequest(Today, "Wrong"), Guid.NewGuid());
        Assert.Equal(ofB.Lines.Select(l => (l.AccountCode, l.Block)), reversal.Lines.Select(l => (l.AccountCode, l.Block)));
        await AssertRefusedAsync(await _manager.PostAsync($"{Blocks}/{b}/delete", null), HttpStatusCode.Conflict, "building.block_in_use");
    }

    [Fact]
    public async Task The_database_refuses_to_remove_a_block_in_use()
    {
        await CreateAsync("5");

        await Assert.ThrowsAnyAsync<DbException>(() => _host.WithDbAsync(db => db.Database.ExecuteSqlAsync(
            $"""DELETE FROM "Building"."Block" WHERE "Id" IN (SELECT "BlockId" FROM "Building"."Apartment")""", TestContext.Current.CancellationToken)));
    }

    [Fact]
    public async Task One_of_two_divisions_at_the_same_moment_wins()
    {
        var answers = await Task.WhenAll(DivideRawAsync("A", "B"), DivideRawAsync("A", "C"));

        Assert.Single(answers, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(answers, r => r.StatusCode is HttpStatusCode.Conflict);
        Assert.Equal(2, await _host.WithDbAsync(db => db.Blocks.CountAsync()));
        Array.ForEach(answers, r => r.Dispose());
    }

    [Fact]
    public async Task Removing_both_blocks_at_the_same_moment_leaves_one()
    {
        var (a, b) = await DividedAsync();

        var answers = await Task.WhenAll(_manager.PostAsync($"{Blocks}/{a}/delete", null), _manager.PostAsync($"{Blocks}/{b}/delete", null));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], answers.Select(r => r.StatusCode).Order());
        Assert.Equal(1, await _host.WithDbAsync(db => db.Blocks.CountAsync()));
        Array.ForEach(answers, r => r.Dispose());
    }

    private static PostAdjustingEntryRequest OfBlocks(long rials, long? expense, long? bank) => new(Today, "Lift", [
        new AdjustingLine("5200", FundCode.ResidentOperating, rials, 0, expense), new AdjustingLine("1100", FundCode.ResidentOperating, 0, rials, bank)]);

    private static CreateApartmentRequest Apartment(string number, long? block, decimal area = 80) => new(number, 1, null, area, 1, 0, 1m, First1404, block);

    private Task<ApartmentDetails> CreateAsync(string number, long? block = null, decimal area = 80) =>
        _manager.PostOkAsync<ApartmentDetails>(Apartments, Apartment(number, block, area));

    private Task<HttpResponseMessage> MoveRawAsync(ApartmentDetails apartment, long block, string number) =>
        _manager.PostAsync($"{Apartments}/{apartment.Apartment.Id}/move", new MoveApartmentRequest(block, number));

    private Task<HttpResponseMessage> DivideRawAsync(string first, string second, params long[] apartments) =>
        _manager.PostAsync(Blocks + "/divide", new DivideBuildingRequest(first, second, apartments));

    private Task<IReadOnlyList<BlockItem>> DivideAsync(params long[] apartments) => ChangeAsync("/divide", new DivideBuildingRequest("A", "B", apartments));

    private async Task<(long A, long B)> DividedAsync()
    {
        var blocks = await DivideAsync();
        return (blocks[0].Id, blocks[1].Id);
    }

    private Task<IReadOnlyList<BlockItem>> ChangeAsync(string path, object? body) => _manager.PostOkAsync<IReadOnlyList<BlockItem>>(Blocks + path, body);

    private async Task<IEnumerable<string>> LabelsAsync(string query) =>
        (await _manager.GetOkAsync<PagedList<ApartmentSummary>>($"{Apartments}?{query}")).Items.Select(a => a.Label);

    private async Task<IEnumerable<long>> AmountsAsync(string query) =>
        (await _manager.GetOkAsync<PagedList<JournalEntryItem>>($"{Entries}?{query}")).Items.Select(e => e.Amount);
}
