using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.Rules;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Web.Client.Components;
using BuildingHub.Web.Client.Features.Access;
using BuildingHub.Web.Client.Features.Building;
using BuildingHub.Web.Client.Features.Charges;
using BuildingHub.Web.Client.Features.Ledger;
using BuildingHub.Web.Client.Features.Rules;
using BuildingHub.Web.Client.Features.Treasury;
using BuildingHub.Web.Client.Session;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;

namespace BuildingHub.Web.Client.Tests.Pages;

/// <summary>Blocks in the client (R-0028 FR-2 to FR-9, AC-1, AC-2; prototypes/m3/blocks.html, apartments.html,
/// settings.html). Synthetic data only.</summary>
public sealed class BlockPagesTests : FormTestContext
{
    private const string InBuilding = "buildings/sample-tower/";

    private static readonly DateOnly Today = new(2026, 12, 21);
    private static readonly ApartmentSummary FiveOfA = new(5, "5", 2, null, true, 80, 1, 0, 1, BlockA);
    private static readonly ApartmentSummary FiveOfB = new(6, "5", 1, null, true, 70, 0, 0, 1, BlockB);
    private static readonly BlockItem[] Two = [new(1, "A", 1, 80), new(2, "B", 0, 0)];

    private static readonly FiscalYearsResponse Years = new(
        [new(2, "1405", new(2026, 3, 21), new(2027, 3, 20), FiscalYearStatus.Open, false, true, 1, null, false, false)], new FiscalYearStart(1, 1), null);

    private static PagedList<ApartmentSummary> List(params ApartmentSummary[] items) => new(items, 1, 50, items.Length);

    private void Data(BlockReference? block)
    {
        Api.WithCharges(block);
        var rule = new RuleItem(5, "آسانسور", "Lift", RuleCategory.NonFinancial,
            [new(9, 1, RuleVersionState.InForce, new(2026, 3, 21), null, null, "متن", null, null, new RuleDecision(1, new(2026, 3, 11), DecisionSource.BuildingMeeting, "Meeting"), null, null)], block);
        Api.Json($"GET {InBuilding}apartments", List(FiveOfA with { Block = block }))
           .Json($"GET {InBuilding}apartments/5", new ApartmentDetails(FiveOfA with { Block = block }, []))
           .Json($"GET {InBuilding}ledger/fiscal-years", Years)
           .Json($"GET {InBuilding}ledger/accounts", new AccountsResponse(new(2026, 3, 21), new(2027, 3, 20), Today, [new(5, "5200", "نظافت", "Cleaning", AccountType.OperationalExpense, false, true, 0)]))
           .Json($"GET {InBuilding}ledger/entries", new PagedList<JournalEntryItem>([], 1, 50, 0))
           .Json($"GET {InBuilding}ledger/entries/7", new JournalEntryDetails(
               7, 2, "1405", 7, Today, JournalEntryKind.Adjusting, "Lift", null, null, "Sample User", new(2026, 12, 21, 7, 0, 0, TimeSpan.Zero), null, null, true,
               [new("5200", "نظافت", "Cleaning", FundCode.ResidentOperating, 10, 0, null, block), new("1100", "بانک", "Bank", FundCode.ResidentOperating, 0, 10, null, block)]))
           .Json($"GET {InBuilding}rules", new[] { rule }).Json($"GET {InBuilding}decisions", Array.Empty<DecisionItem>());
    }

    private string Markup<TPage>(string loaded, Action<ComponentParameterCollectionBuilder<TPage>>? parameters = null)
        where TPage : IComponent
    {
        var page = Render<TPage>(parameters);
        page.WaitForAssertion(() => Assert.Contains(loaded, page.Markup, StringComparison.Ordinal));
        return page.Markup;
    }

    [Fact]
    public void Creating_a_building_says_when_to_divide_it_into_blocks()
    {
        Api.Json("GET access/buildings/allowance", new BuildingAllowanceResponse(true, 0, 2));

        var page = Render<NewBuildingPage>();

        page.WaitForAssertion(() => Assert.Contains("right after creating it", page.Find("[role=note]").TextContent, StringComparison.Ordinal));
    }

    private string[] Pages() =>
    [
        Markup<ApartmentsPage>("values valid today"),
        Markup<ApartmentPage>("Floor", p => p.Add(a => a.Id, 5)),
        Markup<JournalPage>("Fiscal year"),
        Markup<NewEntryPage>("Review and post"),
        Markup<EntryPage>("5200", p => p.Add(e => e.Id, 7)),
        Markup<RulesPage>("Lift"),
        Markup<ExpensesPage>("Pump repair"),
        Markup<ExpensePage>("Pump repair", p => p.Add(e => e.Id, 41)),
        Markup<NewExpensePage>("Record expense"),
        Markup<IncomePage>("Antenna rent"),
        Markup<OtherIncomePage>("Antenna rent", p => p.Add(e => e.Id, 61)),
        Markup<MoneyPage>("Transfers"),
        Markup<ChargesPage>("Costs of Azar"),
        Markup<ChargePage>("Monthly charge", p => p.Add(c => c.Id, 201)),
        Markup<RecurringChargesPage>("Monthly charge"),
    ];

    [Fact]
    [Trait("AC", "R-0028.AC-1")]
    public async Task With_one_block_no_page_mentions_blocks()
    {
        await SignInAsync(1, Role.Manager);
        Data(null);

        Assert.All(Pages(), markup => Assert.DoesNotContain("Block", markup, StringComparison.Ordinal));
    }

    [Fact]
    public async Task With_two_blocks_the_same_pages_name_them()
    {
        await SignInWithBlocksAsync(Role.Manager);
        Data(BlockA);

        Assert.All(Pages(), markup => Assert.Contains("Block", markup, StringComparison.Ordinal));
    }

    [Fact]
    [Trait("AC", "R-0028.AC-2")]
    public async Task Apartments_are_grouped_by_block_and_filtered()
    {
        await SignInWithBlocksAsync(Role.Manager);
        Api.Json($"GET {InBuilding}apartments", List(FiveOfA, FiveOfB)).Problem($"POST {InBuilding}apartments", HttpStatusCode.Conflict, ErrorCodes.ApartmentNumberTaken);
        var page = Render<ApartmentsPage>();
        page.WaitForAssertion(() => Assert.Equal(["Block A", "Block B"], page.FindAll("tr.group").Select(r => r.TextContent.Trim())));
        Assert.Equal(["A-5", "B-5"], page.FindAll("tbody a").Select(a => a.TextContent));

        await ChooseAsync<long>(page, "Block", id => id == 2);
        Assert.Contains("blockId=2", Api.Requests[^1].Path, StringComparison.Ordinal);
        await ClickAsync(page, "Add apartment");
        await TypeAsync(page, "Apartment number", "5");
        await TypeAsync(page, "Area (m²)", "80");
        await ClickAsync(page, "Save");

        Assert.Contains("\"blockId\":2", Assert.Single(Api.Posts($"{InBuilding}apartments")).Body, StringComparison.Ordinal);
        Assert.Contains("Apartment B-5 already exists.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_apartment_moves_to_another_block_under_a_free_number()
    {
        await SignInWithBlocksAsync(Role.Manager);
        Data(BlockA);
        Api.Problem($"POST {InBuilding}apartments/5/move", HttpStatusCode.Conflict, ErrorCodes.ApartmentNumberTaken);
        var page = Render<ApartmentPage>(p => p.Add(a => a.Id, 5));
        page.WaitForAssertion(() => Assert.Contains("Apartment A-5", page.Markup, StringComparison.Ordinal));

        await page.FindAll("button").Single(b => b.TextContent == "Move to another block").ClickAsync(new());
        await ClickAsync(page, "Move");
        Assert.Contains("Apartment B-5 already exists.", page.Markup, StringComparison.Ordinal);
        Api.Json($"POST {InBuilding}apartments/5/move", new ApartmentDetails(FiveOfA with { Number = "6", Block = BlockB }, []));
        await TypeAsync(page, "Number in the new block", "6");
        await ClickAsync(page, "Move");

        Assert.Contains("\"blockId\":2,\"number\":\"6\"", Api.Posts($"{InBuilding}apartments/5/move").Last().Body, StringComparison.Ordinal);
        Assert.Contains("Apartment B-6", page.Markup, StringComparison.Ordinal);
        Assert.Contains("The apartment was moved.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_settings_divide_the_building_r0028_fr2()
    {
        await SignInAsync(1, Role.Manager);
        Api.Json($"GET {InBuilding}apartments", List(FiveOfA with { Block = null }, FiveOfB with { Number = "7", Block = null }))
           .Json($"POST {InBuilding}blocks/divide", Two);
        var page = Render<BlocksCard>();

        await ClickAsync(page, "Divide into blocks");
        await ClickAsync(page, "Divide");
        Assert.Empty(Api.Posts($"{InBuilding}blocks/divide"));
        await TypeAsync(page, "Name of the first block", "A");
        await TypeAsync(page, "Name of the second block", "B");
        var box = page.FindComponents<FluentCheckbox>().Single(c => c.Instance.Label == "Apartment 7");
        await page.InvokeAsync(() => box.Instance.ValueChanged.InvokeAsync(true));
        await ClickAsync(page, "Divide");

        Assert.Contains("\"firstName\":\"A\",\"secondName\":\"B\",\"secondBlockApartmentIds\":[6]", Assert.Single(Api.Posts($"{InBuilding}blocks/divide")).Body, StringComparison.Ordinal);
        Assert.Contains("The building now has two blocks.", page.Markup, StringComparison.Ordinal);
        Assert.Contains("sample-tower/blocks", page.Markup, StringComparison.Ordinal);
        Assert.Equal(2, Services.GetRequiredService<SessionState>().Blocks.Count);
    }

    [Fact]
    public async Task The_manager_adds_orders_and_removes_blocks()
    {
        await SignInWithBlocksAsync(Role.Manager);
        Api.Json($"GET {InBuilding}blocks", Two)
           .Problem($"POST {InBuilding}blocks", HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest, ("name", ErrorCodes.BlockNameTaken));
        var page = Render<BlocksPage>();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("tbody tr").Count));

        await ClickAsync(page, "New block");
        await TypeAsync(page, "Name", "B");
        await ClickAsync(page, "Save");
        Assert.Contains("Another block has this name.", page.Markup, StringComparison.Ordinal);
        Api.Json($"POST {InBuilding}blocks", Two.Append(new BlockItem(3, "C", 0, 0)));
        await TypeAsync(page, "Name", "C");
        await ClickAsync(page, "Save");
        Assert.Contains("Block C was added.", page.Markup, StringComparison.Ordinal);
        Assert.Equal(3, Services.GetRequiredService<SessionState>().Blocks.Count);

        Api.Json($"POST {InBuilding}blocks/order", Two.Reverse());
        await page.Find("button[aria-label='Move block B up']").ClickAsync(new());
        Assert.Contains("[2,1,3]", Assert.Single(Api.Posts($"{InBuilding}blocks/order")).Body, StringComparison.Ordinal);

        // A block with apartments has nothing to confirm.
        await page.Find("button[aria-label='Remove block A']").ClickAsync(new());
        Assert.Contains("It has 1 apartments.", page.Markup, StringComparison.Ordinal);
        Assert.False(HasButton(page, "Remove block"));
        await ClickAsync(page, "Cancel");
        Api.Json($"POST {InBuilding}blocks/2/delete", Array.Empty<BlockItem>());
        await page.Find("button[aria-label='Remove block B']").ClickAsync(new());
        await ClickAsync(page, "Remove block");

        Assert.EndsWith("/sample-tower/apartments", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        Assert.Empty(Services.GetRequiredService<SessionState>().Blocks);
    }

    [Fact]
    public async Task The_auditor_reads_blocks_without_actions()
    {
        await SignInWithBlocksAsync(Role.Auditor);
        Api.Json($"GET {InBuilding}blocks", Two);

        var page = Render<BlocksPage>();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("tbody tr").Count));
        Assert.Empty(page.FindAll("tbody button"));
        Assert.False(HasButton(page, "New block"));
    }

    [Fact]
    public async Task The_journal_is_filtered_by_block_or_the_whole_building_r0028_fr9()
    {
        await SignInWithBlocksAsync(Role.Manager);
        Data(BlockA);
        var page = Render<JournalPage>();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindComponents<ChoiceField<long>>()));

        await ChooseAsync<long>(page, "Block", id => id == 2);
        Assert.Contains("blockId=2", Api.Requests[^1].Path, StringComparison.Ordinal);
        await ChooseAsync<long>(page, "Block", id => id == -1);

        Assert.Contains("wholeBuilding=true", Api.Requests[^1].Path, StringComparison.Ordinal);
        Assert.DoesNotContain("blockId", Api.Requests[^1].Path, StringComparison.Ordinal);
    }
}
