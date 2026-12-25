using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Web.Client.Components;
using BuildingHub.Web.Client.Features.Ledger;
using Bunit;

namespace BuildingHub.Web.Client.Tests.Pages;

/// <summary>Accounts, fiscal years, the journal and adjusting entries (R-0007 FR-1, FR-3 to FR-9, AC-1 to AC-4;
/// prototypes/m2/accounts.html, fiscal-years.html, journal.html, entry.html, manual-entry.html). Synthetic data only.</summary>
public sealed class LedgerPagesTests : FormTestContext
{
    private const string Ledger = "buildings/sample-tower/ledger";

    private static readonly DateTimeOffset Now = new(2026, 12, 21, 7, 12, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 21);

    private static readonly FiscalYearItem Current =
        new(2, "1405", new(2026, 3, 21), new(2027, 3, 20), FiscalYearStatus.Open, false, true, 214, null, false, false);

    private static readonly FiscalYearItem Ended =
        new(1, "1404", new(2025, 3, 21), new(2026, 3, 20), FiscalYearStatus.Open, false, false, 271, null, true, false);

    private static readonly FiscalYearsResponse Years = new([Current, Ended], new FiscalYearStart(1, 1), null);

    private static readonly AccountItem Bank = new(1, "1100", "حساب بانکی", "Bank account", AccountType.Asset, true, true, 68_450_000);
    private static readonly AccountItem Cleaning = new(5, "5200", "نظافت", "Cleaning", AccountType.OperationalExpense, false, true, 8_000_000);
    private static readonly AccountItem Repairs = new(6, "5400", "تعمیرهای جزئی", "Minor repairs", AccountType.OperationalExpense, false, true, 2_800_000);

    private static readonly AccountsResponse Accounts = new(new(2026, 3, 21), new(2027, 3, 20), Today,
    [
        Bank,
        new(2, "1200", "بدهی ساکنان", "Receivables from residents", AccountType.Asset, true, true, 0),
        new(3, "3200", "ماندهٔ صندوق جاری ساکنان", "Resident operating fund balance", AccountType.FundBalance, true, true, 0),
        Cleaning,
        Repairs,
        new(7, "5900", "هزینه‌های جاری دیگر", "Other operational", AccountType.OperationalExpense, false, false, 0),
        new(8, "6900", "بدهی‌های بخشیده", "Write-offs", AccountType.ExceptionalExpense, true, true, 0),
    ]);

    private static readonly JournalEntryDetails Entry = new(
        214, 2, "1405", 214, Today, JournalEntryKind.Adjusting, "Recorded as repairs by mistake.", null, null, "Maryam Sample", Now, null, null, true,
        [
            new("5200", "نظافت", "Cleaning", FundCode.ResidentOperating, 1_200_000, 0, null),
            new("5400", "تعمیرهای جزئی", "Minor repairs", FundCode.ResidentOperating, 0, 1_200_000, null),
        ]);

    private async Task ManagerAsync()
    {
        await SignInAsync(2, Role.Manager);
        Api.Json($"GET {Ledger}/fiscal-years", Years).Json($"GET {Ledger}/accounts", Accounts);
    }

    private IRenderedComponent<EntryPage> RenderEntry(JournalEntryDetails entry)
    {
        Api.Json($"GET {Ledger}/entries/{entry.Id}", entry);
        var page = Render<EntryPage>(p => p.Add(e => e.Id, entry.Id));
        page.WaitForAssertion(() => Assert.Contains($"Entry {entry.Number}", page.Find("h1").TextContent, StringComparison.Ordinal));
        return page;
    }

    [Fact]
    public async Task Accounts_are_grouped_by_type_with_their_balances()
    {
        await ManagerAsync();

        var page = Render<AccountsPage>();

        page.WaitForAssertion(() => Assert.Contains("68,450,000", page.Markup, StringComparison.Ordinal));
        Assert.Equal(["Assets", "Fund balances", "Operational expenses", "Capital and exceptional expenses"], page.FindAll("tr.group").Select(r => r.TextContent.Trim()));
        Assert.Contains("up to 1405/09/30", page.Markup, StringComparison.Ordinal);
        Assert.Contains($"{Ledger}/accounts?fiscalYearId=2", Api.Requests.Select(r => r.Path));

        await ChooseAsync<FiscalYearItem>(page, "Fiscal year", y => y.Label == "1404");
        Assert.EndsWith("fiscalYearId=1", Api.Requests[^1].Path, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_past_manager_sees_the_accounts_without_balances_or_actions()
    {
        await SignInAsync(3, Role.PastManager);
        Api.Json($"GET {Ledger}/fiscal-years", Years).Json($"GET {Ledger}/accounts", Accounts with { Items = [.. Accounts.Items.Select(a => a with { Balance = null })] });

        var page = Render<AccountsPage>();

        page.WaitForAssertion(() => Assert.Contains("Cleaning", page.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Balance (rials)", page.Markup, StringComparison.Ordinal);
        Assert.False(HasButton(page, "Add account"));
        Assert.False(HasButton(page, "Edit"));
    }

    [Fact]
    public async Task Adding_an_account_suggests_the_next_free_code_of_the_group()
    {
        await ManagerAsync();
        Api.Json($"POST {Ledger}/accounts", new AccountItem(20, "1110", "صندوقچه", "Petty cash", AccountType.Asset, false, true, 0));
        var page = Render<AccountsPage>();
        page.WaitForAssertion(() => Assert.True(HasButton(page, "Add account")));
        await ClickAsync(page, "Add account");
        Assert.Equal("5100", page.FindComponents<TextField>().Single(f => f.Instance.Label == "Code").Instance.Value);

        await ChooseAsync<AccountType>(page, "Group", g => g == AccountType.Asset);
        await ClickAsync(page, "Add");
        Assert.Empty(Api.Posts($"{Ledger}/accounts"));
        await TypeAsync(page, "Name in Persian", "صندوقچه");
        await TypeAsync(page, "Name in English", "Petty cash");
        await ClickAsync(page, "Add");

        var body = Api.Posts($"{Ledger}/accounts").Single().Body;
        Assert.Contains("\"code\":\"1110\"", body, StringComparison.Ordinal);
        Assert.Contains("\"type\":\"Asset\"", body, StringComparison.Ordinal);
        Assert.Contains("Account 1110 Petty cash was added.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_account_with_a_balance_is_not_deactivated_and_the_page_says_why()
    {
        await ManagerAsync();
        Api.Problem($"POST {Ledger}/accounts/5/deactivate", HttpStatusCode.Conflict, ErrorCodes.AccountHasBalance);
        var page = Render<AccountsPage>();
        page.WaitForAssertion(() => Assert.True(HasButton(page, "Edit")));

        await PressAsync(page, "Edit Cleaning");
        await PressAsync(page, "Deactivate this account");
        await ClickAsync(page, "Deactivate");

        Assert.Contains("This account has a balance in an open fiscal year.", page.Find("[role=dialog]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_system_account_is_only_renamed()
    {
        await ManagerAsync();
        var page = Render<AccountsPage>();
        page.WaitForAssertion(() => Assert.True(HasButton(page, "Edit")));

        await PressAsync(page, "Edit Bank account");

        Assert.Contains("can be renamed but not deactivated", page.Markup, StringComparison.Ordinal);
        Assert.False(HasButton(page, "Deactivate this account"));
    }

    [Fact]
    public async Task Closing_a_year_shows_each_funds_result_and_sends_the_code_with_one_key_r0007_fr7()
    {
        await ManagerAsync();
        Api.Json($"GET {Ledger}/trial-balance", new TrialBalanceResponse(Ended.StartDate, Ended.EndDate,
            [
                new("1100", "حساب بانکی", "Bank account", AccountType.Asset, FundCode.ResidentOperating, 3_500_000, 0),
                new("4100", "شارژ", "Fixed monthly charges", AccountType.Income, FundCode.ResidentOperating, 0, 372_000_000),
                new("5200", "نظافت", "Cleaning", AccountType.OperationalExpense, FundCode.ResidentOperating, 368_500_000, 0),
                new("4400", "واریز به صندوق ذخیره", "Reserve contributions", AccountType.Income, FundCode.Reserve, 0, 25_200_000),
            ]))
           .Problem($"POST {Ledger}/fiscal-years/1/close", HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest, ("totpCode", ErrorCodes.TotpInvalid));
        var page = Render<FiscalYearsPage>();
        page.WaitForAssertion(() => Assert.Contains("Ready to close", page.Markup, StringComparison.Ordinal));
        await PressAsync(page, "Close year 1404");

        page.WaitForAssertion(() => Assert.Contains("368,500,000", page.Markup, StringComparison.Ordinal));
        Assert.Contains("28,700,000", page.Find("[role=dialog] tr.total").TextContent, StringComparison.Ordinal);
        await ClickAsync(page, "Close year");
        Assert.Empty(Api.Posts($"{Ledger}/fiscal-years/1/close"));
        await TypeAsync(page, "The app's six-digit code", "000000");
        await ClickAsync(page, "Close year");
        Assert.Contains("The code is wrong or has expired.", page.Markup, StringComparison.Ordinal);

        Api.Json($"POST {Ledger}/fiscal-years/1/close", new FiscalYearClosingResponse(1, "1404", FiscalYearStatus.Closed, [272, 273]));
        await TypeAsync(page, "The app's six-digit code", "123456");
        await ClickAsync(page, "Close year");

        Assert.Contains("Fiscal year 1404 is closed. Closing entries: 272, 273.", page.Markup, StringComparison.Ordinal);
        var keys = Api.Posts($"{Ledger}/fiscal-years/1/close").Select(r => r.IdempotencyKey).ToList();
        Assert.Equal(2, keys.Count);
        Assert.True(Guid.TryParse(keys[0], out _));
        Assert.Equal(keys[0], keys[1]);
    }

    [Fact]
    public async Task Reopening_a_year_needs_a_reason_and_a_code()
    {
        await SignInAsync(2, Role.Manager);
        Api.Json($"GET {Ledger}/fiscal-years", Years with { Items = [Current, Ended with { Status = FiscalYearStatus.Closed, ClosedAt = Now, CanClose = false, CanReopen = true }] })
           .Json($"POST {Ledger}/fiscal-years/1/reopen", new FiscalYearClosingResponse(1, "1404", FiscalYearStatus.Open, [274, 275]));
        var page = Render<FiscalYearsPage>();
        page.WaitForAssertion(() => Assert.True(HasButton(page, "Reopen")));
        await PressAsync(page, "Reopen fiscal year 1404");
        await TypeAsync(page, "The app's six-digit code", "123456");
        await ClickAsync(page, "Reopen");
        Assert.Empty(Api.Posts($"{Ledger}/fiscal-years/1/reopen"));

        await TypeAreaAsync(page, "Reason", "A late invoice.");
        await ClickAsync(page, "Reopen");

        Assert.Contains("\"reason\":\"A late invoice.\"", Api.Posts($"{Ledger}/fiscal-years/1/reopen").Single().Body, StringComparison.Ordinal);
        Assert.Contains("Fiscal year 1404 is open again.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "R-0021.AC-10")]
    public async Task Reopening_a_year_can_be_approved_in_the_bot_once_the_reason_is_there()
    {
        const string Approvals = "buildings/sample-tower/access/approvals";
        ApprovalInBot = true;
        await SignInAsync(2, Role.Manager);
        Api.Json($"GET {Ledger}/fiscal-years", Years with { Items = [Current, Ended with { Status = FiscalYearStatus.Closed, ClosedAt = Now, CanClose = false, CanReopen = true }] })
           .Json($"POST {Approvals}", new ApprovalResponse(7, ApprovalState.Waiting, Now.AddMinutes(5)))
           .Json($"GET {Approvals}/7", new ApprovalResponse(7, ApprovalState.Rejected, Now.AddMinutes(5)))
           .Json($"POST {Ledger}/fiscal-years/1/reopen", new FiscalYearClosingResponse(1, "1404", FiscalYearStatus.Open, [274, 275]));
        var page = Render<FiscalYearsPage>();
        page.WaitForAssertion(() => Assert.True(HasButton(page, "Reopen")));
        await PressAsync(page, "Reopen fiscal year 1404");
        await ClickAsync(page, "Approve in the bot");
        Assert.Contains("Required.", page.Markup, StringComparison.Ordinal);
        Assert.Empty(Api.Posts(Approvals));

        await TypeAreaAsync(page, "Reason", "A late invoice.");
        await ClickAsync(page, "Approve in the bot");
        Assert.Contains("The request was rejected in the bot. Nothing was done.", page.Markup, StringComparison.Ordinal);
        Assert.Empty(Api.Posts($"{Ledger}/fiscal-years/1/reopen"));

        Api.Json($"GET {Approvals}/7", new ApprovalResponse(7, ApprovalState.Approved, Now.AddMinutes(5)));
        await ClickAsync(page, "Approve in the bot");

        Assert.Equal("{\"action\":\"ReopenFiscalYear\",\"targetId\":1}", Api.Posts(Approvals).Last().Body);
        var body = Api.Posts($"{Ledger}/fiscal-years/1/reopen").Single().Body;
        Assert.Contains("\"totpCode\":null,\"approvalId\":7", body, StringComparison.Ordinal);
        Assert.Contains("Fiscal year 1404 is open again.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Changing_the_start_of_the_year_shows_the_gap_period_first_r0007_fr5()
    {
        await ManagerAsync();
        Api.Json($"POST {Ledger}/fiscal-years/start", Years with { PlannedStart = new PlannedFiscalYearStart(7, 1, new(2027, 3, 21), new(2027, 9, 23)) });
        var page = Render<FiscalYearsPage>();
        page.WaitForAssertion(() => Assert.Contains("Every year starts on 1 Farvardin.", page.Markup, StringComparison.Ordinal));
        await ClickAsync(page, "Change for future years");
        Assert.Contains("Fiscal years start on this day already.", page.Markup, StringComparison.Ordinal);

        await ChooseAsync<int>(page, "Month", m => m == 7);
        var rows = page.FindAll("[role=dialog] tbody tr").Select(r => string.Join(' ', r.Children.Select(c => c.TextContent.Trim()))).ToList();
        Assert.Equal(["1405, no change 1405/01/01 1405/12/29", "Gap period 1406 1406/01/01 1406/06/31", "1406-1407 1406/07/01 1407/06/31"], rows);
        await ClickAsync(page, "Save changes");

        Assert.Equal("{\"month\":7,\"day\":1}", Api.Posts($"{Ledger}/fiscal-years/start").Single().Body);
        Assert.Contains("from 1406/07/01 on, 1 Mehr", page.Markup, StringComparison.Ordinal);
        Assert.True(HasButton(page, "Cancel the change"));
    }

    [Fact]
    public async Task An_auditor_reads_the_years_without_actions()
    {
        await SignInAsync(3, Role.Auditor);
        Api.Json($"GET {Ledger}/fiscal-years", Years);

        var page = Render<FiscalYearsPage>();

        page.WaitForAssertion(() => Assert.Contains("1404", page.Markup, StringComparison.Ordinal));
        Assert.False(HasButton(page, "Close year"));
        Assert.False(HasButton(page, "Change for future years"));
        Assert.DoesNotContain("Ready to close", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_journal_lists_the_current_year_and_filters_it()
    {
        await ManagerAsync();
        Api.Json($"GET {Ledger}/entries", new PagedList<JournalEntryItem>(
            [
                new(209, 2, 209, Today, JournalEntryKind.Reversal, "The amount was wrong.", 6_500_000, new(205, 205, Today, "Elevator service"), false),
                new(205, 2, 205, Today, JournalEntryKind.Adjusting, "Elevator service", 6_500_000, null, true),
            ], 1, 50, 2));

        var page = Render<JournalPage>();

        page.WaitForAssertion(() => Assert.Contains("Reversal of entry 205", page.Markup, StringComparison.Ordinal));
        Assert.Contains("Reversed", page.FindAll("tbody tr")[1].TextContent, StringComparison.Ordinal);
        Assert.Contains(page.FindAll("a"), a => a.GetAttribute("href") == "sample-tower/journal/205");
        Assert.Contains("fiscalYearId=2", Api.Requests[^1].Path, StringComparison.Ordinal);

        Api.Json($"GET {Ledger}/entries", new PagedList<JournalEntryItem>([], 1, 50, 0));
        await ChooseAsync<string>(page, "Kind", k => k == "Adjusting");
        await ChooseAsync<string>(page, "Account", a => a == "5200");
        await TypeAsync(page, "Search", "مرداد");
        await ClickAsync(page, "Search");

        var path = Api.Requests[^1].Path;
        Assert.Contains("kind=Adjusting", path, StringComparison.Ordinal);
        Assert.Contains("account=5200", path, StringComparison.Ordinal);
        Assert.Contains("search=%D9%85", path, StringComparison.Ordinal);
        Assert.Contains("No entry matches these filters.", page.Markup, StringComparison.Ordinal);
        await ClickAsync(page, "Clear filters");
        Assert.DoesNotContain("kind=", Api.Requests[^1].Path, StringComparison.Ordinal);
        Assert.Contains("No entries yet.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_past_manager_starts_with_all_years_and_posts_nothing_r0004_ac2()
    {
        await SignInAsync(3, Role.PastManager);
        Api.Json($"GET {Ledger}/fiscal-years", Years).Json($"GET {Ledger}/accounts", Accounts).Json($"GET {Ledger}/entries", new PagedList<JournalEntryItem>([], 1, 50, 0));

        var page = Render<JournalPage>();

        page.WaitForAssertion(() => Assert.Contains("No entries yet.", page.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("fiscalYearId", Api.Requests[^1].Path, StringComparison.Ordinal);
        Assert.False(HasButton(page, "New adjusting entry"));
    }

    [Fact]
    public async Task Residents_do_not_read_the_ledger()
    {
        await SignInAsync(4, Role.Resident);

        var page = Render<JournalPage>();

        Assert.Contains("Not available to you", page.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain(Api.Requests, r => r.Path.Contains("ledger", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_entry_is_reversed_with_a_date_and_a_reason_r0007_ac2()
    {
        await ManagerAsync();
        var page = RenderEntry(Entry);
        Assert.Equal("1,200,0001,200,000", string.Concat(page.Find("tr.total").QuerySelectorAll("td.num").Select(c => c.TextContent.Trim())));
        Assert.Contains("Resident operating fund", page.Find(".card h2").TextContent, StringComparison.Ordinal);

        await ClickAsync(page, "Reverse entry");
        await ClickAsync(page, "Reverse entry");
        Assert.Contains("Required.", page.Markup, StringComparison.Ordinal);
        await DateAsync(page, "Reversal date", Today);
        await TypeAreaAsync(page, "Reason", "The amount was wrong.");
        Api.Problem($"POST {Ledger}/entries/214/reverse", HttpStatusCode.Conflict, ErrorCodes.AlreadyReversed);
        await ClickAsync(page, "Reverse entry");
        Assert.Contains("This entry was reversed already.", page.Markup, StringComparison.Ordinal);

        Api.Json($"POST {Ledger}/entries/214/reverse", Entry with { Id = 215, Number = 215 });
        await ClickAsync(page, "Reverse entry");

        var posts = Api.Posts($"{Ledger}/entries/214/reverse").ToList();
        Assert.Equal("{\"date\":\"2026-12-21\",\"reason\":\"The amount was wrong.\"}", posts[1].Body);
        Assert.NotNull(posts[0].IdempotencyKey);
        Assert.Equal(posts[0].IdempotencyKey, posts[1].IdempotencyKey);
        Assert.EndsWith("sample-tower/journal/215?posted=true", Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reversed_entry_links_to_its_reversal_and_has_no_button()
    {
        await ManagerAsync();

        var page = RenderEntry(Entry with { ReversedBy = new(215, 215, Today, "The amount was wrong."), CanReverse = false });

        Assert.Contains("This entry was reversed on 1405/09/30", page.Markup, StringComparison.Ordinal);
        Assert.Contains(page.FindAll("a"), a => a.GetAttribute("href") == "sample-tower/journal/215");
        Assert.False(HasButton(page, "Reverse entry"));
    }

    [Theory]
    [InlineData(JournalEntryKind.Charge, "Undo it on that record's own page")]
    [InlineData(JournalEntryKind.YearClose, "reopening the year reverses it")]
    public async Task Entries_of_records_and_year_closes_say_where_they_are_undone(JournalEntryKind kind, string note)
    {
        await ManagerAsync();

        var page = RenderEntry(Entry with { Kind = kind, CanReverse = false });

        Assert.Contains(note, page.Markup, StringComparison.Ordinal);
        Assert.False(HasButton(page, "Reverse entry"));
    }

    [Fact]
    public async Task An_auditor_cannot_reverse_an_entry()
    {
        await SignInAsync(3, Role.Auditor);

        Assert.False(HasButton(RenderEntry(Entry), "Reverse entry"));
    }

    private async Task<IRenderedComponent<NewEntryPage>> FilledEntryAsync()
    {
        await ManagerAsync();
        var page = Render<NewEntryPage>();
        page.WaitForAssertion(() => Assert.True(HasButton(page, "Review and post")));
        await DateAsync(page, "Date", Today);
        await TypeAreaAsync(page, "Reason", "Recorded as repairs by mistake.");
        await ChooseAsync<AccountItem>(page, "Account", a => a.Code == "5200", 0);
        await AmountAsync(page, "Debit (rials)", "۱٬۲۰۰٬۰۰۰", 0);
        await ChooseAsync<AccountItem>(page, "Account", a => a.Code == "5400", 1);
        await AmountAsync(page, "Credit (rials)", "1,200,000", 1);
        return page;
    }

    [Fact]
    public async Task An_adjusting_entry_is_reviewed_then_posted_once_r0007_fr9()
    {
        var page = await FilledEntryAsync();
        Assert.Contains("Fiscal year 1405, Open", page.FindComponents<DateField>().Single().Instance.Hint, StringComparison.Ordinal);
        // Accounts that forms of their own keep, fund balances and inactive accounts are not offered.
        Assert.Equal(["1100", "5200", "5400", "6900"], page.FindComponents<ChoiceField<AccountItem>>()[0].Instance.Items.Select(a => a.Code));
        Assert.Contains("Balanced", page.Find(".balance").TextContent, StringComparison.Ordinal);

        await ClickAsync(page, "Review and post");
        Assert.Contains("5200 Cleaning, 1,200,000 rials", page.Find("[role=dialog]").TextContent, StringComparison.Ordinal);
        Assert.Empty(Api.Posts($"{Ledger}/entries"));
        Api.On($"POST {Ledger}/entries", _ => throw new HttpRequestException("offline"));
        await ClickAsync(page, "Post entry");
        Api.Json($"POST {Ledger}/entries", Entry);
        await ClickAsync(page, "Review and post");
        await ClickAsync(page, "Post entry");

        var posts = Api.Posts($"{Ledger}/entries").ToList();
        Assert.Equal(posts[0].IdempotencyKey, posts[1].IdempotencyKey);
        Assert.Contains("{\"accountCode\":\"5200\",\"fund\":\"ResidentOperating\",\"debit\":1200000,\"credit\":0,\"blockId\":null}", posts[1].Body, StringComparison.Ordinal);
        Assert.EndsWith("sample-tower/journal/214?posted=true", Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_entry_that_moves_money_between_funds_is_not_sent_r0007_ac1()
    {
        var page = await FilledEntryAsync();
        await ChooseAsync<FundCode>(page, "Fund", f => f == FundCode.Reserve, 1);

        Assert.Contains("Not balanced", page.Find(".balance").TextContent, StringComparison.Ordinal);
        Assert.Contains("1,200,000 rials more debit needed", page.Find(".balance").TextContent, StringComparison.Ordinal);
        await ClickAsync(page, "Review and post");

        Assert.Contains("The entry does not balance in every fund.", page.Markup, StringComparison.Ordinal);
        Assert.Empty(page.FindAll("[role=dialog]"));
    }

    [Fact]
    public async Task A_date_in_a_closed_year_is_refused_with_the_way_to_the_years_r0007_ac4()
    {
        var page = await FilledEntryAsync();
        Api.Problem($"POST {Ledger}/entries", HttpStatusCode.Conflict, ErrorCodes.PeriodClosed);
        await ClickAsync(page, "Review and post");
        await ClickAsync(page, "Post entry");

        Assert.Contains("The fiscal year of this date is closed.", page.Markup, StringComparison.Ordinal);
        Assert.Contains(page.FindAll(".problem-bar a"), a => a.GetAttribute("href") == "sample-tower/fiscal-years");
    }

    [Fact]
    public async Task An_error_of_a_line_shows_on_its_account()
    {
        var page = await FilledEntryAsync();
        Api.Problem($"POST {Ledger}/entries", HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest, ("lines[1].accountCode", ErrorCodes.AccountInactive));
        await ClickAsync(page, "Review and post");
        await ClickAsync(page, "Post entry");

        var accounts = page.FindComponents<ChoiceField<AccountItem>>();
        Assert.Null(accounts[0].Instance.Error);
        Assert.Contains("deactivated", accounts[1].Instance.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, 15, "1406/01/01", "1406/01/14", "1406-1407")]
    [InlineData(12, 29, "1406/01/01", "1406/12/28", "1406-1407")]
    public void The_preview_of_a_new_start_follows_the_official_calendar(int month, int day, string gapStart, string gapEnd, string label)
    {
        var preview = FiscalYearStartPreview.For(new DateOnly(2027, 3, 20), month, day)!;

        Assert.Equal(gapStart, Formatting(preview.Gap.Start));
        Assert.Equal(gapEnd, Formatting(preview.Gap.End));
        Assert.Equal(label, preview.FirstYear.Label);

        static string Formatting(DateOnly date) => Client.Formatting.DateText.Format(date);
    }
}
