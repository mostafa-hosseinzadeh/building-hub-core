using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Rules;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Web.Client.Components;
using BuildingHub.Web.Client.Features.Charges;
using BuildingHub.Web.Client.Features.Treasury;
using BuildingHub.Web.Client.Formatting;
using BuildingHub.Web.Client.Layout;
using Bunit;
using Microsoft.FluentUI.AspNetCore.Components;
using static BuildingHub.Web.Client.Tests.TreasurySamples;

namespace BuildingHub.Web.Client.Tests.Pages;

/// <summary>Charges from the draft to the reversal, and recurring charges (R-0008; prototypes/m3/charges.html, charge.html,
/// templates.html). Synthetic data only.</summary>
public sealed class ChargePagesTests : FormTestContext
{
    private const string Batches = $"{InBuilding}charges/batches";
    private const string Recurrings = $"{InBuilding}charges/recurring";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static readonly string[] PaidApartments = ["1", "6"];

    [Fact]
    public async Task The_list_names_the_month_of_a_charge_and_filters_by_state()
    {
        var page = await OpenListAsync(Role.Manager);

        var rows = page.FindAll("tbody tr");
        Assert.Contains("Azar 1405", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("12,300,000", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("Draft", rows[1].TextContent, StringComparison.Ordinal);
        Assert.True(HasButton(page, "New charge"));

        await ChooseAsync<string>(page, "Status", s => s == "Issued");

        Assert.Contains("state=Issued", Api.Requests[^1].Path, StringComparison.Ordinal);
        Assert.DoesNotContain("wholeBuilding", Api.Requests[^1].Path, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_auditor_reads_a_charge_and_changes_nothing()
    {
        var list = await OpenListAsync(Role.Auditor);
        Assert.False(HasButton(list, "New charge"));

        var page = Render<ChargePage>(p => p.Add(c => c.Id, 201));
        page.WaitForAssertion(() => Assert.Contains("3,000,000 rials per apartment", page.Markup, StringComparison.Ordinal));
        Assert.False(HasButton(page, "Edit"));
        Assert.False(HasButton(page, "Add line"));
        Assert.False(HasButton(page, "Delete draft"));

        await ClickAsync(page, "Preview");

        Assert.Contains("12,300,000 rials", page.Find(".sum").TextContent, StringComparison.Ordinal);
        Assert.False(HasButton(page, "Issue"));
    }

    [Fact]
    public async Task A_new_charge_is_named_after_its_period_and_becomes_a_draft()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithCharges().Json($"POST {Batches}", DraftOf());
        Open("/sample-tower/charges/new?expense=41");
        var page = Render<NewChargePage>();

        await ChooseAsync<DateOnly>(page, "Period", d => d == DateOnly.MinValue);
        await DateAsync(page, "From", new DateOnly(2026, 11, 22));
        await DateAsync(page, "To", new DateOnly(2026, 11, 1));
        await ClickAsync(page, "Make draft");
        Assert.Contains("The end is before the start.", page.Markup, StringComparison.Ordinal);
        Assert.Empty(Api.Posts(Batches));

        await DateAsync(page, "To", AzarLast);
        await ClickAsync(page, "Make draft");

        var sent = Sent<SaveChargeRequest>(Batches);
        Assert.Equal(("Costs of Azar 1405", AzarFirst, AzarLast), (sent.Name, sent.From, sent.To));
        Assert.Empty(sent.Lines!);
        Assert.EndsWith("/sample-tower/charges/201?expense=41", Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_line_from_an_expense_takes_its_category_and_amount()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithCharges()
           .Json($"GET {Batches}/201", DraftOf())
           .Json($"GET {InBuilding}treasury/expenses", new ExpenseList([], 1, 200, 0, 0))
           .Json($"GET {InBuilding}treasury/expenses/41", new ExpenseDetails(Pump with { Category = new(1, "آب", "Water") }, null, [], null))
           .Json($"POST {Batches}/201/update", DraftOf(WaterLine));
        Open("/sample-tower/charges/201?expense=41");
        var page = Render<ChargePage>(p => p.Add(c => c.Id, 201));
        page.WaitForAssertion(() => Assert.Contains("Charge line", page.Markup, StringComparison.Ordinal));

        await ClickAsync(page, "Save line");

        var line = Assert.Single(Sent<SaveChargeRequest>($"{Batches}/201/update").Lines!);
        Assert.Equal((1, 12_000_000, 41), (line!.CategoryId, line.Amount, line.ExpenseId));
        Assert.Equal((SplitMethod.Equal, VacancyTreatment.None), (line.Settings!.SplitMethod, line.Settings.Vacancy));
        Assert.EndsWith("/sample-tower/charges/201", Uri, StringComparison.Ordinal);
        Assert.Single(page.FindAll(".charge-line"));
    }

    [Fact]
    public async Task A_line_follows_a_rule_or_has_settings_of_its_own()
    {
        var page = await OpenDraftAsync();
        Assert.Contains("Follows Monthly charge rule, version 2", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Exempt: apartments 1", page.Markup, StringComparison.Ordinal);
        Api.Json($"POST {Batches}/201/update", DraftOf(MonthlyLine, WaterLine));

        await PressAsync(page, "Edit Monthly charge");
        // A line of the whole building follows building rules only (R-0028 FR-6).
        Assert.Equal([0, 5], page.FindComponents<ChoiceField<long>>().Single(f => f.Instance.Label == "Rule").Instance.Items);
        await AmountAsync(page, "Amount per apartment (rials)", "3,500,000");
        await ClickAsync(page, "Save line");

        var lines = Sent<SaveChargeRequest>($"{Batches}/201/update").Lines!;
        Assert.Equal((3_500_000, 5, null), (lines[0]!.Amount, lines[0]!.RuleId, lines[0]!.Settings));
        Assert.Equal((7_400_000, null, ByResidents, 41), (lines[1]!.Amount, lines[1]!.RuleId, lines[1]!.Settings, lines[1]!.ExpenseId));
        Assert.Equal([1], lines[1]!.ExemptApartmentIds!);
    }

    [Fact]
    public async Task A_manual_list_sends_the_amount_of_each_apartment_and_no_total()
    {
        var page = await OpenDraftAsync();
        Api.Json($"POST {Batches}/201/update", DraftOf(MonthlyLine, WaterLine));

        await PressAsync(page, "Edit Water");
        await ChooseAsync<SplitMethod>(page, "Split", s => s == SplitMethod.ManualList);
        // The form follows the choice at once.
        Assert.Equal(["Apartment 1", "Apartment 2"], page.FindComponents<MoneyInput>().Select(f => f.Instance.Label));
        await ClickAsync(page, "Save line");
        Assert.Contains("Write an amount for at least one apartment.", page.Markup, StringComparison.Ordinal);
        await AmountAsync(page, "Apartment 2", "900,000");
        Assert.Contains("Total: 900,000 rials", page.Markup, StringComparison.Ordinal);
        await ClickAsync(page, "Save line");

        var line = Sent<SaveChargeRequest>($"{Batches}/201/update").Lines![1]!;
        Assert.Null(line.Amount);
        Assert.Null(line.ExemptApartmentIds);
        Assert.Equal([new ApartmentAmount(2, 900_000)], line.ApartmentAmounts!);
    }

    [Fact]
    public async Task Exempting_everyone_or_leaving_the_amount_out_stops_before_sending()
    {
        var page = await OpenDraftAsync();

        await PressAsync(page, "Edit Water");
        await AmountAsync(page, "Total amount (rials)", string.Empty);
        foreach (var box in page.FindComponents<FluentCheckbox>())
        {
            await page.InvokeAsync(() => box.Instance.ValueChanged.InvokeAsync(true));
        }

        await ClickAsync(page, "Save line");

        Assert.Contains("No apartment is left to pay.", page.Markup, StringComparison.Ordinal);
        Assert.Empty(Api.Posts($"{Batches}/201/update"));
    }

    [Fact]
    public async Task An_error_on_a_line_shows_in_its_form()
    {
        var page = await OpenDraftAsync();
        Api.Problem($"POST {Batches}/201/update", HttpStatusCode.BadRequest, "validation.failed", ("lines[1].categoryId", "charges.category_not_offered"));

        await PressAsync(page, "Edit Water");
        await ClickAsync(page, "Save line");

        var field = page.FindComponents<ChoiceField<long>>().Single(f => f.Instance.Label == "Category");
        Assert.False(string.IsNullOrEmpty(field.Instance.Error));
        Assert.Empty(page.FindAll(".problem-bar"));
    }

    [Fact]
    public async Task The_preview_shows_each_payer_with_the_working()
    {
        var page = await OpenPreviewAsync();

        Assert.Contains("Payers: 3", page.Find(".sum").TextContent, StringComparison.Ordinal);
        var rows = page.FindAll("table.data > tbody > tr:not(.total)");
        Assert.Equal(3, rows.Count);
        Assert.Contains("Vacant", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("vacant: 50%", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("From 1405/09/01 to 1405/09/10", rows[1].TextContent, StringComparison.Ordinal);
        Assert.Contains("10 of 30 days", rows[1].TextContent, StringComparison.Ordinal);
        Assert.Contains("2 residents × 10 days; 20 of 100 resident-days", rows[1].TextContent, StringComparison.Ordinal);
        Assert.Contains("rounded up by 10,000", rows[2].TextContent, StringComparison.Ordinal);
        // 2,000,000 + 5,920,000 + 10,000 of rounding + 296,500 of buffer
        Assert.Contains("8,226,500", rows[2].TextContent, StringComparison.Ordinal);

        await PressAsync(page, "By line");

        Assert.Equal(2, page.FindAll("details.history").Count);
        Assert.Contains("1 (exempt)", page.Markup.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_problem_names_the_apartment_and_days_and_stops_the_issue()
    {
        Api.WithCharges().Json($"GET {Batches}/201/preview", Preview with
        {
            Fingerprint = null,
            Problems = [new("charges.no_payer", 1, 2, "2", AzarFirst, new DateOnly(2026, 11, 26))],
        });
        var page = await OpenPreviewAsync(samples: false);

        var problem = page.Find(".problem-bar").TextContent;
        Assert.Contains("Water", problem, StringComparison.Ordinal);
        Assert.Contains("From 1405/09/01 to 1405/09/05", problem, StringComparison.Ordinal);
        Assert.Contains("Nobody owes the share", problem, StringComparison.Ordinal);
        Assert.Contains("sample-tower/occupancy", page.Find(".problem-bar a").GetAttribute("href"), StringComparison.Ordinal);
        Assert.True(page.FindComponents<FluentButton>().Single(b => b.Find("fluent-button").TextContent.Trim() == "Issue").Instance.Disabled);
    }

    [Fact]
    public async Task Issuing_sends_what_was_previewed_with_a_due_date_after_the_issue()
    {
        var page = await OpenPreviewAsync();
        Api.Json($"POST {Batches}/201/issue", IssuedDetails());

        await ClickAsync(page, "Issue");
        Assert.Contains("Payers: 3. Together they will owe 12,300,000 rials.", page.Markup, StringComparison.Ordinal);
        await DateAsync(page, "Issue date", new DateOnly(2026, 12, 22));
        Assert.Contains("Days after issuing: 10", page.Markup, StringComparison.Ordinal);
        await ClickAsync(page, "Issue");

        var post = Assert.Single(Api.Posts($"{Batches}/201/issue"));
        Assert.NotNull(post.IdempotencyKey);
        Assert.Equal(new IssueChargeRequest("fingerprint-1", new(2026, 12, 22), new(2027, 1, 1)), JsonSerializer.Deserialize<IssueChargeRequest>(post.Body!, Json));
        Assert.EndsWith("/sample-tower/charges/201?issued=true", Uri, StringComparison.Ordinal);
        Assert.Contains("sample-tower/journal/231", page.Markup, StringComparison.Ordinal);
        Assert.False(HasButton(page, "Preview"));
    }

    [Fact]
    public async Task An_outdated_preview_asks_for_a_new_one_before_issuing()
    {
        var page = await OpenPreviewAsync();
        Api.Problem($"POST {Batches}/201/issue", HttpStatusCode.Conflict, "charges.preview_outdated");

        await ClickAsync(page, "Issue");
        await ClickAsync(page, "Issue");

        Assert.Contains("Something changed after the preview", page.Markup, StringComparison.Ordinal);
        Assert.Empty(page.FindComponents<IssueChargeDialog>());
        Assert.True(page.FindComponents<FluentButton>().Single(b => b.Find("fluent-button").TextContent.Trim() == "Issue").Instance.Disabled);

        await PressAsync(page, "New preview");

        Assert.DoesNotContain("Something changed after the preview", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_charge_with_payments_is_not_reversed_and_names_the_apartments()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithCharges().Json($"GET {Batches}/201", IssuedDetails())
           .On($"POST {Batches}/201/reverse", _ => FakeApi.Respond(new { code = "charges.batch_has_payments", apartments = PaidApartments }, HttpStatusCode.Conflict));
        var page = Render<ChargePage>(p => p.Add(c => c.Id, 201));
        page.WaitForAssertion(() => Assert.True(HasButton(page, "Reverse charge")));

        await ClickAsync(page, "Reverse charge");
        await TypeAreaAsync(page, "Reason", "Wrong bill");
        await ClickAsync(page, "Reverse");
        Assert.Contains("1, 6", page.Find(".problem-bar").TextContent, StringComparison.Ordinal);

        Api.Json($"POST {Batches}/201/reverse", IssuedDetails(new RecordReversal(236, new(2026, 12, 24), "Wrong bill")));
        await ClickAsync(page, "Reverse");

        Assert.Contains("Wrong bill", page.Markup, StringComparison.Ordinal);
        Assert.False(HasButton(page, "Reverse charge"));
        Api.Json($"POST {Batches}", DraftOf(MonthlyLine, WaterLine) with { Charge = Draft with { Id = 209 } });
        await ClickAsync(page, "New draft from this one");
        Assert.Equal([5, null], Sent<SaveChargeRequest>(Batches).Lines!.Select(l => l!.RuleId));
        Assert.EndsWith("/sample-tower/charges/209", Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_draft_is_deleted_after_a_question()
    {
        var page = await OpenDraftAsync();
        Api.Json($"POST {Batches}/201/delete", Draft);

        await ClickAsync(page, "Delete draft");
        Assert.Empty(Api.Posts($"{Batches}/201/delete"));
        await ClickAsync(page, "Delete draft");

        Assert.Single(Api.Posts($"{Batches}/201/delete"));
        Assert.EndsWith("/sample-tower/charges", Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_name_is_saved_before_the_preview()
    {
        var page = await OpenDraftAsync();
        Api.Json($"POST {Batches}/201/update", DraftOf(MonthlyLine, WaterLine) with { Charge = Draft with { Name = "Autumn" } });

        await TypeAsync(page, "Name", "Autumn");
        await ClickAsync(page, "Preview");

        Assert.Equal("Autumn", Sent<SaveChargeRequest>($"{Batches}/201/update").Name);
        Assert.Contains("Autumn", page.Find("h1").TextContent, StringComparison.Ordinal);
        Assert.Contains("Preview", page.Find("h1").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_recurring_charge_is_issued_for_its_next_period_with_one_action()
    {
        var page = await OpenRecurringAsync();
        Assert.Contains("Next: Dey 1405", page.Markup, StringComparison.Ordinal);
        Assert.Contains("3,000,000 rials per apartment", page.Markup, StringComparison.Ordinal);
        Api.Json($"POST {Recurrings}/401/issue", IssuedDetails());

        await ClickAsync(page, "Issue Dey 1405");
        Assert.Contains("from=2026-12-22&to=2027-01-20", Api.Requests[^1].Path, StringComparison.Ordinal);
        Assert.Contains("Payers: 3. Together they will owe 12,300,000 rials.", page.Markup, StringComparison.Ordinal);
        await ClickAsync(page, "Issue");

        var today = DateText.Today("Asia/Tehran");
        Assert.Equal(
            new IssueRecurringChargeRequest(new(2026, 12, 22), new(2027, 1, 20), "fingerprint-1", today, today.AddDays(10)),
            Sent<IssueRecurringChargeRequest>($"{Recurrings}/401/issue"));
        Assert.EndsWith("/sample-tower/charges/201?issued=true", Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_period_that_was_issued_is_refused_and_a_draft_opens_its_page()
    {
        var page = await OpenRecurringAsync();
        await ClickAsync(page, "Issue Dey 1405");

        await page.InvokeAsync(() => page.FindComponent<PeriodField>().Instance.Changed.InvokeAsync((new DateOnly(2026, 10, 23), new DateOnly(2026, 11, 21))));
        Assert.Contains("issued for this period already", page.Markup, StringComparison.Ordinal);
        Assert.True(page.FindComponents<FluentButton>().Single(b => b.Find("fluent-button").TextContent.Trim() == "Issue").Instance.Disabled);

        Api.Json($"POST {Recurrings}/401/draft", DraftOf(MonthlyLine));
        await page.InvokeAsync(() => page.FindComponent<PeriodField>().Instance.Changed.InvokeAsync((AzarFirst, AzarLast)));
        await ClickAsync(page, "Draft, to add lines");

        Assert.Equal(new DraftRecurringChargeRequest(AzarFirst, AzarLast), Sent<DraftRecurringChargeRequest>($"{Recurrings}/401/draft"));
        Assert.EndsWith("/sample-tower/charges/201", Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_recurring_charge_stops_and_resumes()
    {
        var page = await OpenRecurringAsync();
        Api.Json($"POST {Recurrings}/401/stop", Recurring with { IsActive = false }).Json($"POST {Recurrings}/401/resume", Recurring);

        await ClickAsync(page, "Stop");
        Assert.Contains("Stopped", page.Markup, StringComparison.Ordinal);
        Assert.False(HasButton(page, "Issue Dey 1405"));
        await ClickAsync(page, "Resume");

        Assert.True(HasButton(page, "Issue Dey 1405"));
    }

    [Fact]
    public async Task The_first_line_makes_a_recurring_charge_once_it_has_a_name()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithCharges().Json($"POST {Recurrings}", Recurring);
        var page = Render<RecurringChargePage>();

        await ClickAsync(page, "Add line");
        Assert.DoesNotContain(page.FindComponents<ChoiceField<long>>(), f => f.Instance.Label.StartsWith("Recovers", StringComparison.Ordinal));
        // Major repairs has no income account, so charges do not offer it.
        Assert.Equal([0, 1, 3], page.FindComponents<ChoiceField<long>>().Single(f => f.Instance.Label == "Category").Instance.Items);
        await ChooseAsync<long>(page, "Category", c => c == 3);
        await AmountAsync(page, "Total amount (rials)", "3,000,000");
        await ClickAsync(page, "Save line");
        Assert.Contains("Enter the name first.", page.Markup, StringComparison.Ordinal);
        Assert.Empty(Api.Posts(Recurrings));

        await TypeAsync(page, "Name", "Monthly charge");
        await ClickAsync(page, "Save line");

        Assert.Equal("Monthly charge", Sent<SaveRecurringChargeRequest>(Recurrings).Name);
        Assert.EndsWith("/sample-tower/charges/recurring/401", Uri, StringComparison.Ordinal);
        // Its last line stays: without lines there is nothing to issue.
        Assert.False(HasButton(page, "Remove"));
    }

    [Fact]
    public async Task A_line_of_one_block_offers_its_rules_and_apartments()
    {
        await SignInWithBlocksAsync(Role.Manager);
        Api.WithCharges(BlockA);
        var list = Render<ChargesPage>();
        list.WaitForAssertion(() => Assert.Contains("Whole building, Block A", list.Markup, StringComparison.Ordinal));
        var page = Render<ChargePage>(p => p.Add(c => c.Id, 201));
        page.WaitForAssertion(() => Assert.True(HasButton(page, "Edit")));

        await PressAsync(page, "Edit Monthly charge");
        Assert.Equal([0, 5, 6], page.FindComponents<ChoiceField<long>>().Single(f => f.Instance.Label == "Rule").Instance.Items);
        Assert.Equal(2, page.FindComponents<FluentCheckbox>().Count);
        await page.InvokeAsync(() => page.FindComponent<BlockField>().Instance.ValueChanged.InvokeAsync(2));

        Assert.Equal([0, 5], page.FindComponents<ChoiceField<long>>().Single(f => f.Instance.Label == "Rule").Instance.Items);
        Assert.Empty(page.FindComponents<FluentCheckbox>());
    }

    [Fact]
    public async Task An_expense_leads_to_a_charge_that_recovers_it()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithCharges();

        var page = Render<ExpensePage>(p => p.Add(e => e.Id, 41));

        page.WaitForAssertion(() => Assert.Contains("sample-tower/charges/new?expense=41", page.Markup, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("2", "10")]
    [InlineData("A-2", "A-10")]
    [InlineData("A-10", "B-1")]
    public void Apartments_sort_as_people_count_them(string first, string second) =>
        Assert.True(string.CompareOrdinal(ChargesText.ApartmentOrder(first), ChargesText.ApartmentOrder(second)) < 0);

    [Fact]
    public async Task Only_the_closest_page_is_current_in_the_menu()
    {
        await SignInAsync(1, Role.Manager);
        Open("/sample-tower/charges/recurring/401");

        var menu = Render<NavMenu>();

        Assert.Equal("sample-tower/charges/recurring", Assert.Single(menu.FindAll("a[aria-current=page]")).GetAttribute("href"));
    }

    private T Sent<T>(string path) => JsonSerializer.Deserialize<T>(Api.Posts(path).Last().Body!, Json)!;

    private async Task<IRenderedComponent<ChargesPage>> OpenListAsync(Role role)
    {
        await SignInAsync(1, role);
        Api.WithCharges();
        var page = Render<ChargesPage>();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("tbody tr").Count));
        return page;
    }

    private async Task<IRenderedComponent<ChargePage>> OpenDraftAsync(bool samples = true)
    {
        await SignInAsync(1, Role.Manager);
        if (samples)
        {
            Api.WithCharges();
        }

        var page = Render<ChargePage>(p => p.Add(c => c.Id, 201));
        page.WaitForAssertion(() => Assert.Contains("Follows Monthly charge rule, version 2", page.Markup, StringComparison.Ordinal));
        return page;
    }

    private async Task<IRenderedComponent<ChargePage>> OpenPreviewAsync(bool samples = true)
    {
        var page = await OpenDraftAsync(samples);
        await ClickAsync(page, "Preview");
        return page;
    }

    private async Task<IRenderedComponent<RecurringChargesPage>> OpenRecurringAsync()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithCharges();
        var page = Render<RecurringChargesPage>();
        page.WaitForAssertion(() => Assert.True(HasButton(page, "Issue Dey 1405")));
        return page;
    }
}
