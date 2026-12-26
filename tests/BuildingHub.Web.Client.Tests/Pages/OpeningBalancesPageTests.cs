using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.People;
using BuildingHub.Web.Client.Features.Charges;
using BuildingHub.Web.Client.Features.Ledger;
using BuildingHub.Web.Client.Features.Treasury;
using BuildingHub.Web.Client.Session;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;
using static BuildingHub.Web.Client.Tests.TreasurySamples;

namespace BuildingHub.Web.Client.Tests.Pages;

/// <summary>The start of the books in the client (R-0032 FR-3 to FR-7, FR-9, AC-1, AC-2, AC-6;
/// prototypes/m3/opening-balances.html). Synthetic data only.</summary>
public sealed class OpeningBalancesPageTests : FormTestContext
{
    private const string Opening = $"{InBuilding}ledger/opening-balances";
    private const string Code = "The app's six-digit code";
    private const string Start = "Confirm and start the books";
    private static readonly DateOnly StartDate = new(2026, 9, 23);

    private static readonly TenureSummary[] Tenures =
    [
        new(12, 2, "2", TenureKind.Residency, new(2025, 3, 21), null, 32, "Reza Test", []),
        new(11, 1, "1", TenureKind.Ownership, new(2025, 3, 21), null, null, null, [new(31, "Ali Sample", 100)]),
        new(13, 2, "2", TenureKind.Ownership, new(2025, 3, 21), null, null, null, [new(33, "Mina Sample", 100)]),
        new(14, 2, "2", TenureKind.Residency, new(2024, 3, 21), new(2025, 3, 20), 34, "Leila Test", []),
        new(15, 1, "1", TenureKind.Residency, StartDate.AddDays(1), null, 35, "Came Later", []),
    ];

    private static readonly OpeningBalancesResponse Empty = new(OpeningBalancesStatus.Draft, StartDate, new(2027, 3, 20), null, null, "f0", 80_000_000, 80_000_000, [], [], [], []);

    private static readonly OpeningBalancesResponse Filled = Empty with
    {
        Fingerprint = "f1",
        BankDifference = 0,
        Funds = [new(FundCode.ResidentOperating, 80_000_000, 2_000_000, 8_000_000, 0, 4_000_000, 86_000_000, null)],
        Debts = [new(12, "2", TenureKind.Residency, ["Reza Test"], FundCode.ResidentOperating, 8_000_000, StartDate, 0)],
        OwedToManagers = [new(81, "Sample User", FundCode.ResidentOperating, 4_000_000)],
    };

    private static readonly OpeningBalancesResponse Started = Filled with
    {
        Status = OpeningBalancesStatus.Confirmed,
        ConfirmedAt = Moment,
        ConfirmedBy = "Sample User",
        Fingerprint = "f2",
        Funds = [Filled.Funds[0] with { JournalEntryId = 5 }],
    };

    private IRenderedComponent<OpeningBalancesPage> Page(OpeningBalancesResponse opening)
    {
        Api.WithTreasury()
           .Json($"GET {InBuilding}apartments", new PagedList<ApartmentSummary>(
               [new(1, "1", 1, null, true, null, null, null, null), new(2, "2", 1, null, true, null, null, null, null), new(3, "3", 2, null, true, null, null, null, null)], 1, 200, 3))
           .Json($"GET {InBuilding}people/tenures", new PagedList<TenureSummary>(Tenures, 1, 200, 5))
           .Json($"GET {Opening}", opening);
        var page = Render<OpeningBalancesPage>();
        page.WaitForAssertion(() => Assert.Contains("Opening balance sheet", page.Markup, StringComparison.Ordinal));
        return page;
    }

    private static string Payer(string field, string apartment, string name) => $"{field}, apartment \u2068{apartment}\u2069, {name}";

    private static bool IsDisabled(IRenderedComponent<IComponent> page, string button) =>
        page.FindComponents<FluentButton>().Last(b => b.Find("fluent-button").TextContent.Trim() == button).Instance.Disabled == true;

    private static string Text(IRenderedComponent<IComponent> page) => page.Markup.Replace("\u2066", "", StringComparison.Ordinal).Replace("\u2069", "", StringComparison.Ordinal);

    [Fact]
    [Trait("AC", "R-0032.AC-1")]
    public async Task A_draft_is_written_on_one_page_and_saved()
    {
        await SignInAsync(1, Role.Manager);
        var page = Page(Empty);
        Api.Json($"POST {Opening}/draft", Filled);

        // The owner pays where nobody lives, otherwise the resident; apartment 3 has nobody.
        Assert.Equal(["1", "2"], page.FindAll("section[aria-labelledby=opening-payers] tbody tr td:first-child").Select(c => c.TextContent.Trim()));
        Assert.Contains("Nobody is recorded on the start day for: <bdi>3</bdi>", page.Markup, StringComparison.Ordinal);
        await AmountAsync(page, "Resident operating fund, in the bank", "80000000");
        await AmountAsync(page, "Resident operating fund, cash", "2000000");
        await AmountAsync(page, Payer("Owes (rials)", "2", "Reza Test"), "8000000");
        await DateAsync(page, Payer("Owed since", "2", "Reza Test"), StartDate.AddDays(-30));
        await AmountAsync(page, Payer("Paid in advance (rials)", "1", "Ali Sample"), "1000000");
        await AmountAsync(page, "Resident operating fund (rials)", "4000000");
        // The sheet follows what is typed.
        Assert.Contains("86,000,000", page.Find("section[aria-labelledby=opening-sheet]").TextContent, StringComparison.Ordinal);
        await ClickAsync(page, "Save draft");

        var body = Assert.Single(Api.Posts($"{Opening}/draft")).Body!;
        Assert.Contains("{\"fund\":\"ResidentOperating\",\"bank\":80000000,\"cashBox\":2000000}", body, StringComparison.Ordinal);
        Assert.Contains("\"debts\":[{\"tenureId\":12,\"amount\":8000000,\"fund\":\"ResidentOperating\",\"owedSince\":\"2026-08-24\"}]", body, StringComparison.Ordinal);
        Assert.Contains("\"credits\":[{\"tenureId\":11,\"amount\":1000000,\"fund\":\"Owner\"}]", body, StringComparison.Ordinal);
        Assert.Contains("\"owedToManagers\":[{\"fund\":\"ResidentOperating\",\"amount\":4000000,\"managementTermId\":81}]", body, StringComparison.Ordinal);
        Assert.Contains("The draft was saved.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "R-0032.AC-2")]
    public async Task Books_do_not_start_while_the_funds_differ_from_the_bank()
    {
        await SignInAsync(1, Role.Manager);
        var page = Page(Empty);
        Api.Json($"POST {Opening}/draft", Empty with { BankDifference = 1_000_000, Funds = [new(FundCode.Owner, 79_000_000, 0, 0, 0, 0, 79_000_000, null)] });

        await AmountAsync(page, "Owner fund, in the bank", "79000000");

        Assert.Contains("79,000,000 rials in the bank: 1,000,000 rials less than the building’s part", Text(page), StringComparison.Ordinal);
        Assert.True(IsDisabled(page, Start));
        await ClickAsync(page, "Save draft");
        Assert.Contains("The draft was saved.", page.Markup, StringComparison.Ordinal);
        await AmountAsync(page, "Owner fund, in the bank", "81000000");
        Assert.Contains("1,000,000 rials more than", Text(page), StringComparison.Ordinal);
        await AmountAsync(page, "Owner fund, in the bank", "80000000");
        Assert.False(IsDisabled(page, Start));
    }

    [Fact]
    public async Task Another_debt_joins_the_table_after_its_apartment()
    {
        await SignInAsync(1, Role.Manager);
        var page = Page(Filled);

        await ClickAsync(page, "Add another debt");
        await ClickAsync(page, "Add");
        Assert.Contains("Required.", page.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Came Later", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Leila Test, Resident until", page.Markup, StringComparison.Ordinal);
        await ChooseAsync<long>(page, "Payer", id => id == 12);
        Assert.Contains("The table has a row for this payer and fund already.", page.Markup, StringComparison.Ordinal);
        await ChooseAsync<long>(page, "Payer", id => id == 13);
        await AmountAsync(page, "Owes (rials)", "5000000");
        await ClickAsync(page, "Add");

        Assert.Empty(page.FindAll("[role=dialog]"));
        Assert.Equal(["1", "2", "2"], page.FindAll("section[aria-labelledby=opening-payers] tbody tr td:first-child").Select(c => c.TextContent.Trim()));
        Api.Json($"POST {Opening}/draft", Filled);
        await ClickAsync(page, "Save draft");
        Assert.Contains("{\"tenureId\":13,\"amount\":5000000,\"fund\":\"Owner\",\"owedSince\":null}", Assert.Single(Api.Posts($"{Opening}/draft")).Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Errors_are_shown_at_the_figure_they_are_about()
    {
        await SignInAsync(1, Role.Manager);
        var page = Page(Filled);
        Api.Problem($"POST {Opening}/draft", HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest, ("debts[1].amount", ErrorCodes.OutOfRange), ("startDate", ErrorCodes.OutOfRange));

        await DateAsync(page, Payer("Owed since", "1", "Ali Sample"), StartDate.AddDays(1));
        await ClickAsync(page, "Save draft");
        Assert.Contains("This has to be the start day or before it.", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Look at the marked fields first.", page.Markup, StringComparison.Ordinal);
        Assert.Empty(Api.Posts($"{Opening}/draft"));
        await DateAsync(page, Payer("Owed since", "1", "Ali Sample"), StartDate);
        await ClickAsync(page, "Save draft");
        Assert.Contains("Write what is owed, or clear the date.", page.Markup, StringComparison.Ordinal);
        await AmountAsync(page, Payer("Owes (rials)", "1", "Ali Sample"), "100");
        await ClickAsync(page, "Save draft");

        // The second debt sent is that of apartment 2.
        Assert.Null(Debt("1", "Ali Sample").Instance.Error);
        Assert.NotNull(Debt("2", "Reza Test").Instance.Error);
        Assert.Contains("The start day has not come yet.", page.Markup, StringComparison.Ordinal);

        IRenderedComponent<Client.Components.MoneyInput> Debt(string apartment, string name) =>
            page.FindComponents<Client.Components.MoneyInput>().Single(m => m.Instance.Label == Payer("Owes (rials)", apartment, name));
    }

    [Fact]
    [Trait("AC", "R-0032.AC-1")]
    public async Task Confirming_saves_shows_the_sums_and_starts_the_books_once()
    {
        await SignInAsync(1, Role.Manager);
        var session = Services.GetRequiredService<SessionState>();
        session.Update(session.Building! with { IsLive = false });
        var page = Page(Filled);
        Api.Json($"POST {Opening}/draft", Filled)
           .Problem($"POST {Opening}/confirm", HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest, ("totpCode", ErrorCodes.InvalidFormat));

        await ClickAsync(page, Start);
        Assert.Single(Api.Posts($"{Opening}/draft"));
        Assert.Contains("with balances of 86,000,000 rials together. Debts: 1, together 8,000,000 rials. Their payers see them.", string.Join(' ', Text(page).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)), StringComparison.Ordinal);
        await ClickAsync(page, "Confirm and start");
        Assert.Empty(Api.Posts($"{Opening}/confirm"));
        await TypeAsync(page, Code, "000000");
        await ClickAsync(page, "Confirm and start");
        Assert.Single(page.FindAll("[role=dialog]"));
        Api.Json($"POST {Opening}/confirm", Started);
        await TypeAsync(page, Code, "123456");
        await ClickAsync(page, "Confirm and start");

        var posts = Api.Posts($"{Opening}/confirm").ToList();
        Assert.Equal("{\"fingerprint\":\"f1\",\"totpCode\":\"123456\",\"approvalId\":null}", posts[1].Body);
        Assert.Equal(posts[0].IdempotencyKey, Assert.IsType<string>(posts[1].IdempotencyKey));
        Assert.Contains("The books started on", page.Markup, StringComparison.Ordinal);
        Assert.Contains("journal/5", page.Markup, StringComparison.Ordinal);
        Assert.Empty(page.FindAll("[role=dialog]"));
        Assert.True(session.BooksStarted);
    }

    [Fact]
    public async Task An_approval_in_the_bot_confirms_without_a_code()
    {
        const string Approvals = $"{InBuilding}access/approvals";
        ApprovalInBot = true;
        await SignInAsync(1, Role.Manager);
        var page = Page(Filled);
        Api.Json($"POST {Opening}/draft", Filled).Json($"POST {Opening}/confirm", Started)
           .Json($"POST {Approvals}", new ApprovalResponse(7, ApprovalState.Waiting, Moment.AddMinutes(5)))
           .Json($"GET {Approvals}/7", new ApprovalResponse(7, ApprovalState.Approved, Moment.AddMinutes(5)));

        await ClickAsync(page, Start);
        await ClickAsync(page, "Approve in the bot");

        page.WaitForAssertion(() => Assert.Equal("{\"fingerprint\":\"f1\",\"totpCode\":null,\"approvalId\":7}", Assert.Single(Api.Posts($"{Opening}/confirm")).Body), TimeSpan.FromSeconds(10));
        Assert.Equal("{\"action\":\"ConfirmOpeningBalances\",\"targetId\":null}", Assert.Single(Api.Posts(Approvals)).Body);
    }

    [Fact]
    public async Task Figures_changed_by_somebody_else_are_shown_before_confirming()
    {
        await SignInAsync(1, Role.Manager);
        var page = Page(Filled);
        Api.Json($"POST {Opening}/draft", Filled).Problem($"POST {Opening}/confirm", HttpStatusCode.Conflict, ErrorCodes.OpeningBalancesChanged);

        await ClickAsync(page, Start);
        await TypeAsync(page, Code, "123456");
        await ClickAsync(page, "Confirm and start");

        Assert.Empty(page.FindAll("[role=dialog]"));
        Assert.Contains("somebody changed the figures", page.Markup, StringComparison.Ordinal);
        Assert.True(IsDisabled(page, Start));
        Api.Json($"GET {Opening}", Filled with { Debts = [Filled.Debts[0] with { Amount = 9_000_000 }] });
        await PressAsync(page, "Show the new figures");
        page.WaitForAssertion(() => Assert.False(IsDisabled(page, Start)));
        Assert.Contains("9,000,000", page.Find("section[aria-labelledby=opening-sheet]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Books_do_not_start_before_the_start_day()
    {
        await SignInAsync(1, Role.Manager);
        var page = Page(Filled with { StartDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30) });

        Assert.Contains("The start day has not come yet.", page.Markup, StringComparison.Ordinal);
        Assert.True(IsDisabled(page, Start));
        Assert.False(IsDisabled(page, "Save draft"));
    }

    [Fact]
    [Trait("AC", "R-0032.FR-9")]
    public async Task A_correction_shows_only_what_changes_and_needs_a_reason()
    {
        await SignInAsync(1, Role.Manager);
        var page = Page(Started with { Debts = [Started.Debts[0] with { Paid = 2_000_000 }] });
        await ClickAsync(page, "Correct the figures");
        page.WaitForAssertion(() => Assert.True(HasButton(page, "Continue")));

        await ClickAsync(page, "Continue");
        Assert.Contains("No figure was changed.", page.Markup, StringComparison.Ordinal);
        await AmountAsync(page, Payer("Owes (rials)", "2", "Reza Test"), "1000000");
        Assert.Contains("2,000,000 rials of it was paid already", Text(page), StringComparison.Ordinal);
        await ClickAsync(page, "Continue");
        Assert.Empty(page.FindAll("[role=dialog]"));
        await AmountAsync(page, Payer("Owes (rials)", "2", "Reza Test"), "7000000");
        await AmountAsync(page, "Building’s part of the bank account (rials)", "81000000");
        Assert.True(IsDisabled(page, "Continue"));
        await AmountAsync(page, "Resident operating fund, in the bank", "81000000");
        await ClickAsync(page, "Continue");

        Assert.Equal(
            ["Resident operating fund, in the bank 80,000,000 81,000,000", "Building’s part of the bank account 80,000,000 81,000,000", "Debt of apartment \u20682\u2069, Reza Test 8,000,000 7,000,000"],
            page.FindAll("[role=dialog] tbody tr").Select(r => string.Join(' ', r.Children.Select(c => c.TextContent.Trim()))));
        Api.Json($"POST {Opening}/correct", Started with { Fingerprint = "f3" });
        await TypeAsync(page, Code, "123456");
        await ClickAsync(page, "Post the correction");
        Assert.Empty(Api.Posts($"{Opening}/correct"));
        await TypeAreaAsync(page, "Reason", "Counted twice.");
        await ClickAsync(page, "Post the correction");

        var post = Assert.Single(Api.Posts($"{Opening}/correct"));
        Assert.NotNull(post.IdempotencyKey);
        Assert.Contains("\"debts\":[{\"tenureId\":12,\"amount\":7000000,\"fund\":\"ResidentOperating\",\"owedSince\":null}]", post.Body, StringComparison.Ordinal);
        Assert.Contains("\"reason\":\"Counted twice.\",\"fingerprint\":\"f2\",\"totpCode\":\"123456\",\"bankBuildingBalance\":81000000", post.Body, StringComparison.Ordinal);
        Assert.Contains("The correction was posted", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Errors_of_a_correction_return_to_the_form()
    {
        await SignInAsync(1, Role.Manager);
        var page = Page(Started);
        Api.Problem($"POST {Opening}/correct", HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest, ("figures.debts[0].amount", ErrorCodes.OpeningDebtPaid));
        await ClickAsync(page, "Correct the figures");
        page.WaitForAssertion(() => Assert.True(HasButton(page, "Continue")));
        await AmountAsync(page, Payer("Owes (rials)", "2", "Reza Test"), "5000000");
        await ClickAsync(page, "Continue");
        // Only the balance of the fund follows from the debt.
        Assert.Equal(2, page.FindAll("[role=dialog] tbody tr").Count);
        await TypeAreaAsync(page, "Reason", "Counted twice.");
        await TypeAsync(page, Code, "123456");
        await ClickAsync(page, "Post the correction");

        Assert.Empty(page.FindAll("[role=dialog]"));
        Assert.Contains("More than this was paid of the opening debt already.", page.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Role.Auditor)]
    [InlineData(Role.Administrator)]
    public async Task Others_who_read_the_ledger_only_see_the_figures(Role role)
    {
        await SignInAsync(1, role);
        var session = Services.GetRequiredService<SessionState>();
        session.Update(session.Building! with { IsLive = false });
        var page = Page(Started);

        // The manager started the books after this user signed in.
        Assert.True(session.BooksStarted);
        Assert.Contains("Reza Test", page.Markup, StringComparison.Ordinal);
        Assert.Contains("86,000,000", page.Markup, StringComparison.Ordinal);
        Assert.False(HasButton(page, "Correct the figures"));
        Assert.Empty(page.FindAll("fluent-text-input"));
    }

    [Fact]
    public async Task Closed_figures_are_not_corrected()
    {
        await SignInAsync(1, Role.Manager);
        var page = Page(Started with { Status = OpeningBalancesStatus.Closed });

        Assert.Contains("The initial period is closed", page.Markup, StringComparison.Ordinal);
        Assert.False(HasButton(page, "Correct the figures"));
    }

    [Fact]
    [Trait("AC", "R-0032.AC-6")]
    public async Task Before_the_start_the_pages_that_record_money_say_so_and_record_nothing()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury().WithCharges();
        var session = Services.GetRequiredService<SessionState>();
        session.Update(session.Building! with { IsLive = false });

        Assert.True(IsDisabled(Notice<ExpensesPage>("New expense"), "New expense"));
        Assert.True(IsDisabled(Notice<IncomePage>("New income"), "New income"));
        Assert.True(IsDisabled(Notice<MoneyPage>("Move between funds"), "Move between funds"));
        Assert.True(IsDisabled(Notice<JournalPage>("New adjusting entry"), "New adjusting entry"));
        Assert.True(IsDisabled(Notice<NewExpensePage>("Record expense"), "Record expense"));
        // Drafts of charges are made all the same.
        Assert.Contains("charges/new", Notice<ChargesPage>("New charge").Markup, StringComparison.Ordinal);
        Notice<RecurringChargesPage>("New recurring charge");

        session.Update(session.Building! with { IsLive = true });
        Assert.DoesNotContain("have not started yet", Render<ExpensesPage>().Markup, StringComparison.Ordinal);

        IRenderedComponent<IComponent> Notice<T>(string button)
            where T : class, IComponent
        {
            var page = Render<T>();
            page.WaitForAssertion(() => Assert.True(HasButton(page, button), $"{typeof(T).Name}: {button}"));
            Assert.Contains("have not started yet", page.Markup, StringComparison.Ordinal);
            Assert.Contains("sample-tower/opening-balances", page.Markup, StringComparison.Ordinal);
            return page;
        }
    }
}
