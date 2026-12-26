using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Web.Client.Components;
using BuildingHub.Web.Client.Features.Building;
using BuildingHub.Web.Client.Features.Ledger;
using BuildingHub.Web.Client.Features.Treasury;
using Bunit;
using Microsoft.AspNetCore.Components;
using static BuildingHub.Web.Client.Tests.TreasurySamples;

namespace BuildingHub.Web.Client.Tests.Pages;

/// <summary>Expenses, other income and cost categories in the client (R-0012 FR-1, FR-3, FR-5; R-0008 FR-2; R-0028 FR-7;
/// prototypes/m3/expenses.html, income.html, cost-categories.html). Synthetic data only.</summary>
public sealed class SpendingPagesTests : FormTestContext
{
    private const string Expenses = $"{InBuilding}treasury/expenses";

    private static Task RadioAsync<T>(IRenderedComponent<IComponent> cut, string label, T value) =>
        cut.InvokeAsync(() => cut.FindComponents<RadioField<T>>().Single(f => f.Instance.Label == label).Instance.ValueChanged.InvokeAsync(value));

    private static bool Has(IRenderedComponent<IComponent> cut, string text) => cut.Markup.Contains(text, StringComparison.Ordinal);

    private IRenderedComponent<NewExpensePage> NewExpense()
    {
        var page = Render<NewExpensePage>();
        page.WaitForAssertion(() => Assert.True(HasButton(page, "Record expense")));
        return page;
    }

    private static async Task FillAsync(IRenderedComponent<IComponent> page, string amount, long category = 2)
    {
        await AmountAsync(page, "Amount (rials)", amount);
        await ChooseAsync<long>(page, "Category", id => id == category);
        await TypeAsync(page, "Description", "Pump repair");
        await ChooseAsync<long>(page, "Provider", id => id == 7);
    }

    [Fact]
    [Trait("AC", "R-0028.AC-4")]
    public async Task An_expense_above_what_is_left_of_its_block_warns_and_is_still_recorded()
    {
        await SignInWithBlocksAsync(Role.Manager);
        Api.WithTreasury(BlockA).Json($"POST {Expenses}", new RecordExpenseResponse(new(Pump with { Block = BlockA }, null, [], null), [new(ExpenseWarningKind.BlockShort, 2_000_000)]));
        var page = NewExpense();

        await FillAsync(page, "12000000");
        Assert.False(Has(page, "short"));
        await ChooseAsync<long>(page, "Block", id => id == 1);

        Assert.Contains("Block A has 10,000,000 rials in the Owner fund; this expense leaves it 2,000,000 rials short", page.Markup, StringComparison.Ordinal);
        await ClickAsync(page, "Record expense");
        Assert.Contains("\"blockId\":1", Assert.Single(Api.Posts(Expenses)).Body, StringComparison.Ordinal);
        Assert.EndsWith("/sample-tower/expenses/41?recorded=true", Uri, StringComparison.Ordinal);

        var recorded = Render<ExpensePage>(p => p.Add(e => e.Id, 41));
        recorded.WaitForAssertion(() => Assert.Contains("Block A is now 2,000,000 rials short in the Owner fund.", recorded.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_category_suggests_the_fund_and_the_provider_its_default_number()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury().Problem($"POST {Expenses}", HttpStatusCode.ServiceUnavailable, "server.unavailable");
        var page = NewExpense();

        await ClickAsync(page, "Record expense");
        Assert.Empty(Api.Posts(Expenses));
        Assert.Contains("Required.", page.Markup, StringComparison.Ordinal);
        await FillAsync(page, "12000000");
        Assert.Contains("Capital; reported apart", page.Markup, StringComparison.Ordinal);
        Assert.Contains("This expense has no attachment.", page.Markup, StringComparison.Ordinal);
        await ClickAsync(page, "Record expense");
        await ClickAsync(page, "Record expense");

        var posts = Api.Posts(Expenses).ToList();
        Assert.Equal(2, posts.Count);
        Assert.All(posts, p => Assert.Contains("\"fund\":\"Owner\",\"amount\":12000000,\"description\":\"Pump repair\",\"paidFrom\":\"Bank\",\"blockId\":null,\"providerId\":7,\"paymentDetailId\":11,\"payeeName\":null", p.Body, StringComparison.Ordinal));
        Assert.NotNull(posts[0].IdempotencyKey);
        Assert.Equal(posts[0].IdempotencyKey, posts[1].IdempotencyKey);
    }

    [Fact]
    public async Task Cash_to_someone_paid_once_names_the_payee_and_no_number()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury().Json($"POST {Expenses}", new RecordExpenseResponse(new(Pump, null, [], null), []));
        var page = NewExpense();

        await FillAsync(page, "500000", category: 1);
        await RadioAsync(page, "Paid from", PaidFrom.CashBox);
        Assert.DoesNotContain(page.FindComponents<ChoiceField<long>>(), f => f.Instance.Label == "Paid to");
        await RadioAsync(page, "Payee", true);
        await ClickAsync(page, "Record expense");
        Assert.Empty(Api.Posts(Expenses));
        await TypeAsync(page, "Payee's name", "Plumber");
        await ClickAsync(page, "Record expense");

        Assert.Contains("\"fund\":\"ResidentOperating\",\"amount\":500000,\"description\":\"Pump repair\",\"paidFrom\":\"CashBox\",\"blockId\":null,\"providerId\":null,\"paymentDetailId\":null,\"payeeName\":\"Plumber\"",
            Assert.Single(Api.Posts(Expenses)).Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_manager_without_own_details_is_led_to_record_them()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury().Problem($"POST {Expenses}", HttpStatusCode.Conflict, ErrorCodes.ManagerPaymentDetailsRequired);
        var page = NewExpense();

        await FillAsync(page, "500000");
        await RadioAsync(page, "Paid from", PaidFrom.Manager);
        await ClickAsync(page, "Record expense");

        Assert.Contains(page.FindAll("a"), a => a.TextContent == "Record my details" && a.GetAttribute("href") == "sample-tower/manager-account");
    }

    [Fact]
    public async Task The_attachment_warning_can_be_turned_off_for_the_building()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury().Json($"GET {InBuilding.TrimEnd('/')}", SampleBuilding with { WarnMissingAttachments = true })
           .Json($"POST {InBuilding}update", SampleBuilding with { WarnMissingAttachments = false })
           .Json($"POST {InBuilding}settings", SampleBuilding with { WarnMissingAttachments = false });
        var settings = Render<SettingsPage>();
        settings.WaitForAssertion(() => Assert.True(HasButton(settings, "Save")));
        var box = settings.FindComponents<Microsoft.FluentUI.AspNetCore.Components.FluentCheckbox>().Single(c => c.Instance.Label == "Warn when an expense has no attachment");
        Assert.True(box.Instance.Value);
        await settings.InvokeAsync(() => box.Instance.ValueChanged.InvokeAsync(false));
        await ClickAsync(settings, "Save");
        Assert.Contains("\"warnMissingAttachments\":false", Api.Requests.Last(r => r.Method == "POST").Body, StringComparison.Ordinal);

        var page = NewExpense();
        await FillAsync(page, "500000");

        Assert.False(Has(page, "This expense has no attachment."));
    }

    [Fact]
    public async Task Expenses_are_filtered_and_added_up()
    {
        await SignInWithBlocksAsync(Role.Auditor);
        Api.WithTreasury(BlockA);
        var page = Render<ExpensesPage>();
        page.WaitForAssertion(() => Assert.Contains("Pump repair", page.Markup, StringComparison.Ordinal));
        Assert.Contains("No attachment", page.Find("tbody").TextContent, StringComparison.Ordinal);
        Assert.Contains("12,000,000", page.Find("tr.total").TextContent, StringComparison.Ordinal);
        Assert.False(HasButton(page, "New expense"));

        await ChooseAsync<long>(page, "Category", id => id == 2);
        await ChooseAsync<string>(page, "Fund", f => f == "Reserve");
        await ChooseAsync<long>(page, "Block", id => id == -1);

        Assert.All(["categoryId=2", "fund=Reserve", "wholeBuilding=true", "sort=date"], part => Assert.Contains(part, Api.Requests[^1].Path, StringComparison.Ordinal));
        Api.Json($"GET {Expenses}", new ExpenseList([], 1, 50, 0, 0));
        await ChooseAsync<long>(page, "Category", id => id == 1);
        Assert.Contains("No expense matches these filters.", page.Markup, StringComparison.Ordinal);
        await ClickAsync(page, "Clear filters");
        Assert.DoesNotContain("categoryId", Api.Requests[^1].Path, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "R-0027.AC-5")]
    public async Task An_expense_shows_the_number_of_that_day_and_is_reversed_with_a_reason()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury();
        var page = Render<ExpensePage>(p => p.Add(e => e.Id, 41));
        page.WaitForAssertion(() => Assert.Contains("IR59 0990 0000 0000 0100 2003 01", page.Markup, StringComparison.Ordinal));
        Assert.Contains("as it was that day", page.Markup, StringComparison.Ordinal);

        await ClickAsync(page, "Reverse expense");
        await ClickAsync(page, "Reverse");
        Assert.Empty(Api.Posts($"{Expenses}/41/reverse"));
        await TypeAreaAsync(page, "Reason", "Typed wrongly.");
        Api.Json($"POST {Expenses}/41/reverse", new ExpenseDetails(Pump with { IsReversed = true }, null, [], new(52, Day, "Typed wrongly.")));
        await ClickAsync(page, "Reverse");

        var post = Assert.Single(Api.Posts($"{Expenses}/41/reverse"));
        Assert.NotNull(post.IdempotencyKey);
        Assert.Contains("\"reason\":\"Typed wrongly.\"", post.Body, StringComparison.Ordinal);
        Assert.Contains("Typed wrongly.", page.Markup, StringComparison.Ordinal);
        Assert.Contains("sample-tower/journal/52", page.Markup, StringComparison.Ordinal);
        Assert.False(HasButton(page, "Reverse expense"));
    }

    [Fact]
    public async Task The_administrator_reads_an_expense_with_a_masked_number_and_no_actions()
    {
        await SignInAsync(1, Role.Administrator);
        Api.WithTreasury().Json($"GET {Expenses}/41", new ExpenseDetails(Pump with { PaidTo = Pump.PaidTo! with { Number = null } }, null, [], null));

        var page = Render<ExpensePage>(p => p.Add(e => e.Id, 41));

        page.WaitForAssertion(() => Assert.Contains("•••• 0301", page.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("0990", page.Markup, StringComparison.Ordinal);
        Assert.False(HasButton(page, "Reverse expense"));
        Assert.False(HasButton(page, "Add files"));
    }

    [Fact]
    public async Task Other_income_is_recorded_on_an_account_of_its_own_and_opens_its_record()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury().Json($"POST {InBuilding}treasury/other-income", Antenna);
        var page = Render<IncomePage>();
        page.WaitForAssertion(() => Assert.Contains("Antenna rent", page.Markup, StringComparison.Ordinal));
        Assert.Contains("fiscalYearId=2", Api.Requests[^1].Path, StringComparison.Ordinal);

        await ClickAsync(page, "New income");
        Assert.Equal([3L], page.FindComponents<ChoiceField<long>>().Single(f => f.Instance.Label == "Category").Instance.Items);
        await AmountAsync(page, "Amount (rials)", "15000000");
        await TypeAsync(page, "Description", "Antenna rent");
        await ClickAsync(page, "Record");

        Assert.Contains("\"accountId\":3,\"fund\":\"Owner\",\"amount\":15000000", Assert.Single(Api.Posts($"{InBuilding}treasury/other-income")).Body, StringComparison.Ordinal);
        Assert.EndsWith("/sample-tower/income/61?recorded=true", Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Other_income_is_reversed_on_its_own_page()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury().Json($"POST {InBuilding}treasury/other-income/61/reverse", Antenna with { Reversal = new(63, Day, "Not received.") });
        var page = Render<OtherIncomePage>(p => p.Add(i => i.Id, 61));
        page.WaitForAssertion(() => Assert.Contains("invoice.pdf", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Reverse income");
        await TypeAreaAsync(page, "Reason", "Not received.");
        await ClickAsync(page, "Reverse");

        Assert.Contains("sample-tower/journal/63", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_category_offers_only_accounts_that_charges_and_expenses_may_use()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury().Json($"POST {InBuilding}charges/cost-categories", new[] { Water });
        var page = Render<CostCategoriesPage>();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("tbody tr").Count));

        await ClickAsync(page, "New category");
        long[] Offered(string label) => [.. page.FindComponents<ChoiceField<long>>().Single(f => f.Instance.Label == label).Instance.Items];
        Assert.Equal([1L, 3L, 0L], Offered("Income account"));
        Assert.Equal([4L, 6L, 0L], Offered("Expense account"));
        await TypeAsync(page, "Name in Persian", "سم‌پاشی");
        await TypeAsync(page, "Name in English", "Pest control");
        await ClickAsync(page, "Save");
        Assert.Contains("Choose an income account, an expense account, or both.", page.Markup, StringComparison.Ordinal);
        await ChooseAsync<long>(page, "Expense account", id => id == 4);
        await ClickAsync(page, "Save");

        Assert.Contains("\"payer\":\"Resident\",\"fund\":\"ResidentOperating\",\"incomeAccountId\":null,\"expenseAccountId\":4", Assert.Single(Api.Posts($"{InBuilding}charges/cost-categories")).Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_category_in_use_keeps_its_payer_fund_and_accounts()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury().Json($"POST {InBuilding}charges/cost-categories/2/deactivate", new[] { Water, Repairs with { IsActive = false } });
        var page = Render<CostCategoriesPage>();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("tbody tr").Count));

        await PressAsync(page, "Edit Major repairs");
        Assert.DoesNotContain(page.FindComponents<ChoiceField<long>>(), f => f.Instance.Label == "Expense account");
        Assert.Contains("6200", page.Find("dl.facts").TextContent, StringComparison.Ordinal);
        await ClickAsync(page, "Deactivate");

        Assert.Contains("Inactive", page.Find("tbody").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Expense", 41L, Role.Manager, "sample-tower/expenses/41")]
    [InlineData("ChargeBatch", 201L, Role.Auditor, "sample-tower/charges/201")]
    [InlineData("OtherIncome", 61L, Role.Auditor, "sample-tower/income/61")]
    [InlineData("Transfer", 71L, Role.Manager, "sample-tower/money")]
    [InlineData("ManagerReimbursement", 91L, Role.PastManager, "sample-tower/manager-account")]
    [InlineData("Expense", 41L, Role.PastManager, null)]
    public async Task A_journal_entry_leads_to_its_record(string source, long id, Role role, string? href)
    {
        await SignInAsync(1, role);
        Api.Json($"GET {InBuilding}ledger/entries/51", new JournalEntryDetails(
            51, 2, "1405", 9, Day, JournalEntryKind.Expense, "Pump repair", source, id, "Sample User", Moment, null, null, false,
            [
                new("6200", "تعمیر", "Major repairs", FundCode.Owner, 10, 0, null, null, null, new JournalLineApartment(5, "A-5", TenureKind.Ownership)),
                new("1100", "بانک", "Bank", FundCode.Owner, 0, 6, null, null, new(21, MoneyAccountKind.Bank, "بانک نمونه", "Sample Bank", "0301")),
                new("1110", "نقد", "Cash box", FundCode.Owner, 0, 4, null, null, new(22, MoneyAccountKind.CashBox, null, null, null)),
            ]));

        var page = Render<EntryPage>(p => p.Add(e => e.Id, 51));

        page.WaitForAssertion(() => Assert.Contains("on that record's own page", page.Markup, StringComparison.Ordinal));
        Assert.Contains("Sample Bank", page.Markup, StringComparison.Ordinal);
        Assert.Single(page.FindAll(".iban"));
        string?[] links = [.. page.FindAll("a").Select(a => a.GetAttribute("href"))];
        Assert.Contains("sample-tower/apartments/5", links);
        string line = page.Find("table.lines tbody td").TextContent;
        Assert.Contains("Owner", line, StringComparison.Ordinal);
        Assert.Matches(@"\sApartment \u2068A-5", line);
        if (href is null)
        {
            Assert.DoesNotContain("sample-tower/expenses/41", links);
        }
        else
        {
            Assert.Contains(href, links);
        }
    }
}
