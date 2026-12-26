using System.Net;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.Rules;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Domain.Access;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using BuildingHub.Integration.Tests.People;
using BuildingHub.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using static BuildingHub.Integration.Tests.Ledger.LedgerData;
using static BuildingHub.Integration.Tests.Treasury.TreasuryData;

namespace BuildingHub.Integration.Tests.Treasury;

/// <summary>Expenses, personal expenses and their reimbursement, other income, transfers and cost categories (R-0012, R-0027
/// FR-5, FR-6, FR-8, R-0007 FR-8, R-0011 FR-6), with their entries of the standard table.</summary>
public sealed class SpendingTests(DatabaseFixture database) : IAsyncLifetime
{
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
    [Trait("AC", "R-0012.AC-1")]
    [Trait("AC", "R-0027.AC-4")]
    public async Task What_the_manager_pays_is_owed_to_them_until_it_is_paid_back()
    {
        await ReceiveAsync(_manager, 5_000_000, MoneyAccountKind.Bank);
        var personal = await NewExpenseAsync(_manager, 2_000_000, PaidFrom.Manager);
        await AssertRefusedAsync(await PostAsync(ExpensesPath, personal), HttpStatusCode.Conflict, "treasury.manager_payment_details_required");
        await AssertRefusedAsync(await PostAsync(Reimbursements, Reimburse(100)), HttpStatusCode.Conflict, "treasury.manager_payment_details_required");

        await OwnDetailsAsync(_host, _manager);
        var expense = await RecordAsync(_manager, personal);
        Assert.Equal("Sample Manager", expense.PaidBy);
        Assert.Equal(
            [("5400", FundCode.ResidentOperating, 2_000_000L, 0L), ("2200", FundCode.ResidentOperating, 0L, 2_000_000L)],
            await LinesAsync(_manager, expense.Expense.JournalEntryId));
        Assert.Equal((5_000_000L, 2_000_000L), await BankAndOwedAsync());

        await AssertFieldsAsync(await PostAsync(Reimbursements, Reimburse(2_000_001)), "amounts[0].amount: treasury.more_than_owed");
        await AssertFieldsAsync(
            await PostAsync(Reimbursements, Reimburse(100) with { Amounts = [new(FundCode.Owner, 100)] }), "amounts[0].amount: treasury.more_than_owed");
        var paid = await _manager.PostOkAsync<ReimbursementDetails>(Reimbursements, Reimburse(1_500_000), Guid.NewGuid());
        Assert.Equal((IbanB, "Sample Manager", ""), (paid.PaidTo!.Number, paid.PaidTo.HolderName, paid.Description));
        Assert.Equal(
            [("2200", FundCode.ResidentOperating, 1_500_000L, 0L), ("1100", FundCode.ResidentOperating, 0L, 1_500_000L)],
            await LinesAsync(_manager, paid.JournalEntryId));
        Assert.Equal((3_500_000L, 500_000L), await BankAndOwedAsync());

        var account = Assert.Single(await _manager.GetOkAsync<IReadOnlyList<ManagerAccount>>(TreasuryRoot + "/manager-accounts"));
        Assert.True(account is { IsOwn: true, HasPaymentDetails: true, Owed: 500_000 });
        Assert.Equal([2_000_000L, 500_000L], account.Lines.Select(l => l.OwedAfter));
        Assert.Equal(paid.Id, account.Lines[1].ReimbursementId);

        // Taking the expense back now would leave the manager owing the building.
        var expensePath = $"{ExpensesPath}/{expense.Expense.Id}/reverse";
        await AssertRefusedAsync(await PostAsync(expensePath, Wrong), HttpStatusCode.Conflict, "treasury.expense_reimbursed");
        var undone = await _manager.PostOkAsync<ReimbursementDetails>($"{Reimbursements}/{paid.Id}/reverse", Wrong, Guid.NewGuid());
        Assert.Equal("Wrong", undone.Reversal!.Reason);
        await _manager.PostOkAsync<ExpenseDetails>(expensePath, Wrong, Guid.NewGuid());
        Assert.Equal((5_000_000L, 0L), await BankAndOwedAsync());
    }

    [Fact]
    public async Task A_manager_appointed_again_sees_every_term_and_later_all_of_their_own()
    {
        await ReceiveAsync(_manager, 5_000_000, MoneyAccountKind.Bank);
        await OwnDetailsAsync(_host, _manager);
        await RecordAsync(_manager, await NewExpenseAsync(_manager, 2_000_000, PaidFrom.Manager));
        var first = Assert.Single(await AccountsAsync(_manager));
        var managerId = await _host.WithDbAsync(db => db.ManagementTerms.Select(t => t.UserId).SingleAsync());
        var nextId = await StaffAccounts.CreateAsync(_host, "nextmanager", null);
        await _host.WithDbAsync(async db =>
        {
            await StaffAccounts.ActivateAsync(db, nextId);
            return 0;
        });

        await HandOverAsync(nextId);
        await HandOverAsync(managerId);

        // The manager again: every term, and what the first one is still owed can be paid back. Payment details are of a term.
        using var again = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
        var all = await AccountsAsync(again);
        Assert.Equal([(true, true, false), (false, false, false), (true, false, true)], all.Select(a => (a.IsOwn, a.EndedAt is null, a.HasPaymentDetails)));
        Assert.Equal((first.ManagementTermId, 2_000_000L), (all[2].ManagementTermId, all[2].Owed));
        await again.PostOkAsync<ReimbursementDetails>(Reimbursements, Reimburse(500_000) with { ManagementTermId = first.ManagementTermId }, Guid.NewGuid());

        await HandOverAsync(nextId);

        // A past manager with two terms: both of them, and not the two of the other manager.
        using var past = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
        var own = await AccountsAsync(past);
        Assert.Equal([(all[0].ManagementTermId, 0L), (first.ManagementTermId, 1_500_000L)], own.Select(a => (a.ManagementTermId, a.Owed)));
        Assert.All(own, a => Assert.True(a is { IsOwn: true, EndedAt: not null }));
        var details = await past.GetOkAsync<IReadOnlyList<ManagerPaymentDetails>>(PeopleRoot + "/manager-payment-details");
        Assert.Equal(own.Select(a => a.ManagementTermId), details.Select(d => d.ManagementTermId));
        Assert.Null(Assert.Single(details[1].PaymentDetails).Number);
        using var next = await StaffAccounts.SignInAsync(_host, "nextmanager", StaffAccounts.Password);
        Assert.Equal(4, (await AccountsAsync(next)).Count);

        static Task<IReadOnlyList<ManagerAccount>> AccountsAsync(ApiClient client) => client.GetOkAsync<IReadOnlyList<ManagerAccount>>(TreasuryRoot + "/manager-accounts");

        // What a handover will do (milestone 6).
        Task HandOverAsync(long to) => _host.WithDbAsync(async db =>
        {
            var now = DateTimeOffset.UtcNow;
            await db.ManagementTerms.Where(t => t.EndedAt == null).ExecuteUpdateAsync(s => s.SetProperty(t => t.EndedAt, now));
            db.ManagementTerms.Add(ManagementTerm.StartFirst(to, now));
            return await db.SaveChangesAsync();
        });
    }

    [Fact]
    [Trait("AC", "R-0027.AC-5")]
    public async Task An_expense_keeps_the_payment_detail_it_was_paid_to()
    {
        var category = (await _manager.GetOkAsync<IReadOnlyList<ServiceCategoryItem>>("service-categories"))[0].Id;
        var provider = await ProviderAsync("Sample Cleaner");
        var details = $"{PeopleRoot}/providers/{provider}/payment-details";
        var first = Assert.Single(await _manager.PostOkAsync<IReadOnlyList<PaymentDetailItem>>(details, Detail(IbanA)));
        var expense = (await NewExpenseAsync(_manager, 700)) with { ProviderId = provider, PayeeName = null };
        var recorded = await RecordAsync(_manager, expense);
        Assert.Equal((IbanA, "0301", "Sample Cleaner"), (recorded.Expense.PaidTo!.Number, recorded.Expense.PaidTo.Last4, recorded.Expense.Payee));

        await _manager.PostOkAsync<IReadOnlyList<PaymentDetailItem>>($"{details}/{first.Id}/update", Detail(IbanB));
        Assert.Equal(IbanA, (await _manager.GetOkAsync<ExpenseDetails>($"{ExpensesPath}/{recorded.Expense.Id}")).Expense.PaidTo!.Number);

        // Cash goes to no account, and another provider's detail is refused.
        Assert.Null((await RecordAsync(_manager, expense with { PaidFrom = PaidFrom.CashBox })).Expense.PaidTo);
        var other = await ProviderAsync("Sample Cleaner Again");
        await AssertFieldsAsync(await PostAsync(ExpensesPath, expense with { ProviderId = other, PaymentDetailId = first.Id }), "paymentDetailId: validation.unknown_reference");
        await AssertFieldsAsync(await PostAsync(ExpensesPath, expense with { PaidFrom = PaidFrom.CashBox, PaymentDetailId = first.Id }), "paymentDetailId: validation.not_applicable");

        // The administrator sees the last digits only.
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        Assert.Null((await admin.GetOkAsync<ExpenseDetails>($"{ExpensesPath}/{recorded.Expense.Id}")).Expense.PaidTo!.Number);
        var stored = await _host.WithDbAsync(db => db.IdempotencyRecords.AsNoTracking().Select(r => r.Response).ToListAsync());
        Assert.DoesNotContain(stored, r => r.Contains(IbanA, StringComparison.Ordinal));

        // The history follows a merge (R-0027 FR-8).
        await _manager.PostOkAsync<PartySummary>(
            $"{PeopleRoot}/parties/{provider}/merge", new MergePartiesRequest(other, StaffAccounts.TotpCode(_host, "manager")));
        var history = await ListAsync($"?providerId={other}");
        Assert.Equal((2, 1_400L), (history.Total, history.TotalAmount));

        async Task<long> ProviderAsync(string name) => (await _manager.PostOkAsync<SaveProviderResponse>(
            PeopleRoot + "/providers", new SaveProviderRequest(PeopleData.Real(name), null, null, [category], null))).Provider.Party.Id;

        SavePaymentDetailRequest Detail(string iban) => new(BankNumberKind.Iban, iban, null, "Sample Holder", true, StaffAccounts.TotpCode(_host, "manager"));
    }

    [Fact]
    public async Task Expenses_are_listed_filtered_warned_about_and_reversed_once()
    {
        await ReceiveAsync(_manager, 1_000, MoneyAccountKind.Bank);
        var invoice = await _manager.UploadOkAsync(SampleImages.Pdf(), "invoice.pdf");
        var plain = await NewExpenseAsync(_manager, 400);
        var key = Guid.NewGuid();
        var first = await _manager.PostOkAsync<RecordExpenseResponse>(ExpensesPath, plain, key);
        Assert.Equal([new ExpenseWarning(ExpenseWarningKind.NoAttachment, null)], first.Warnings);
        Assert.Equal(first.Expense.Expense.Id, (await _manager.PostOkAsync<RecordExpenseResponse>(ExpensesPath, plain, key)).Expense.Expense.Id);
        Assert.Equal(AccountType.OperationalExpense, first.Expense.Expense.Kind);

        var repairs = plain with { CategoryId = await CategoryAsync(_manager, "Major repairs"), Amount = 900, PaidFrom = PaidFrom.CashBox, FileIds = [invoice.Id] };
        var second = await _manager.PostOkAsync<RecordExpenseResponse>(ExpensesPath, repairs, Guid.NewGuid());
        Assert.Equal([new ExpenseWarning(ExpenseWarningKind.FundShort, 300)], second.Warnings);
        Assert.Equal((AccountType.CapitalExpense, "invoice.pdf"), (second.Expense.Expense.Kind, Assert.Single(second.Expense.Files).Name));
        using (var file = await _manager.GetAsync($"buildings/sample-tower/files/{invoice.Id}"))
        {
            Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        }

        Assert.Equal((2, 1_300L), Totals(await ListAsync("")));
        Assert.Equal((1, 400L), Totals(await ListAsync("?withoutAttachment=true")));
        Assert.Equal((1, 900L), Totals(await ListAsync($"?categoryId={repairs.CategoryId}&fund=ResidentOperating&from={Today:yyyy-MM-dd}&to={Today:yyyy-MM-dd}")));
        Assert.Equal((0, 0L), Totals(await ListAsync("?paidByManager=true")));
        Assert.Equal([900L, 400L], (await ListAsync("?sort=amount&dir=desc")).Items.Select(e => e.Amount));

        var path = $"{ExpensesPath}/{second.Expense.Expense.Id}/reverse";
        await AssertFieldsAsync(await PostAsync(path, Wrong with { Reason = " " }), "reason: validation.required");
        await AssertFieldsAsync(await PostAsync(path, Wrong with { Date = Today.AddDays(-1) }), "date: validation.out_of_range");
        var answers = await Task.WhenAll(PostAsync(path, Wrong), PostAsync(path, Wrong));
        Assert.Single(answers, r => r.StatusCode == HttpStatusCode.OK);
        await ApiClient.AssertProblemAsync(answers.Single(r => r.StatusCode != HttpStatusCode.OK), HttpStatusCode.Conflict, "ledger.already_reversed");
        Array.ForEach(answers, r => r.Dispose());
        Assert.Equal((2, 400L), Totals(await ListAsync("")));

        // It is undone on its own page, not in the journal (R-0007 FR-3).
        await AssertRefusedAsync(
            await PostAsync($"{Root}/entries/{first.Expense.Expense.JournalEntryId}/reverse", new ReverseEntryRequest(Today, "Wrong")), HttpStatusCode.Conflict, "ledger.entry_not_reversible");

        // The attachment may come later; the warning can be turned off (R-0012 FR-5).
        var late = await _manager.UploadOkAsync(SampleImages.Pdf("2"), "late.pdf");
        Assert.Single((await _manager.PostOkAsync<ExpenseDetails>($"{ExpensesPath}/{first.Expense.Expense.Id}/files", new AddRecordFilesRequest([late.Id]))).Files);
        var settings = new UpdateBuildingSettingsRequest("Sample Tower", null, null, First1403, CurrencyUnit.Irt, DigitStyle.Western, WarnMissingAttachments: false);
        Assert.False((await _manager.PostOkAsync<BuildingResponse>("buildings/sample-tower/settings", settings)).WarnMissingAttachments);
        Assert.False((await _manager.PostOkAsync<BuildingResponse>("buildings/sample-tower/settings", settings with { WarnMissingAttachments = null })).WarnMissingAttachments);
        Assert.Empty((await _manager.PostOkAsync<RecordExpenseResponse>(ExpensesPath, plain, Guid.NewGuid())).Warnings);
    }

    [Fact]
    public async Task Wrong_input_is_told_by_field_and_a_closed_year_stays_closed()
    {
        var expense = await NewExpenseAsync(_manager, 100);
        await AssertFieldsAsync(
            await PostAsync(ExpensesPath, expense with { Amount = 0, Date = Today.AddDays(1), Description = " ", CategoryId = 0, BlockId = 0, ProviderId = 0 }),
            "date: validation.out_of_range",
            "amount: validation.must_be_positive",
            "description: validation.required",
            "payeeName: validation.not_applicable",
            "categoryId: validation.unknown_reference",
            "blockId: validation.unknown_reference",
            "providerId: validation.unknown_reference");
        await AssertFieldsAsync(
            await PostAsync(ExpensesPath, expense with { CategoryId = await CategoryAsync(_manager, "Monthly charge") }), "categoryId: charges.category_not_offered");
        await AssertRefusedAsync(await _manager.PostAsync(ExpensesPath, expense), HttpStatusCode.BadRequest, "idempotency.key_required");

        await RecordAsync(_manager, expense with { Date = First1403 });
        await CloseAsync(_host, _manager, await YearIdAsync(_manager, "1403"));
        await AssertRefusedAsync(await PostAsync(ExpensesPath, expense with { Date = Last1403 }), HttpStatusCode.Conflict, "ledger.period_closed");
        Assert.Equal(1, (await ListAsync("")).Total);
    }

    [Fact]
    [Trait("AC", "R-0011.AC-3")]
    public async Task Money_moves_to_the_bank_and_between_funds_but_no_more_than_there_is()
    {
        await ReceiveAsync(_manager, 3_000_000, MoneyAccountKind.CashBox);
        await ReceiveAsync(_manager, 1_000_000, MoneyAccountKind.CashBox, FundCode.Reserve);
        var deposit = new DepositCashRequest(Today, [new(FundCode.ResidentOperating, 3_000_000)]);
        await AssertFieldsAsync(
            await PostAsync(Transfers + "/cash-deposit", deposit with { Amounts = [new(FundCode.ResidentOperating, 1), new(FundCode.Reserve, 1_000_001)] }),
            "amounts[1].amount: treasury.balance_too_low");
        var before = (await MoneyAsync(_manager)).Funds.Select(f => f.Bank + f.Cash).ToList();
        var moved = await _manager.PostOkAsync<TransferItem>(Transfers + "/cash-deposit", deposit, Guid.NewGuid());
        Assert.Equal(
            [("1100", FundCode.ResidentOperating, 3_000_000L, 0L), ("1110", FundCode.ResidentOperating, 0L, 3_000_000L)], await LinesAsync(_manager, moved.JournalEntryId));
        var after = await MoneyAsync(_manager);
        Assert.Equal((3_000_000L, 1_000_000L), (after.BankBalance, after.CashBalance));
        Assert.Equal(before, after.Funds.Select(f => f.Bank + f.Cash));

        var transfer = new MoveBetweenFundsRequest(Today, 0, FundCode.ResidentOperating, FundCode.Owner, 500_000, MoneyAccountKind.Bank);
        await AssertFieldsAsync(await PostAsync(Transfers + "/between-funds", transfer), "decisionId: validation.unknown_reference");
        var decision = await _manager.PostOkAsync<DecisionDetails>("buildings/sample-tower/decisions", new RecordDecisionRequest(Today, DecisionSource.BuildingMeeting, "Autumn meeting", null, null));
        transfer = transfer with { DecisionId = decision.Id };
        await AssertFieldsAsync(await PostAsync(Transfers + "/between-funds", transfer with { Amount = 3_000_001 }), "amount: treasury.balance_too_low");
        await AssertFieldsAsync(await PostAsync(Transfers + "/between-funds", transfer with { To = transfer.From }), "to: validation.duplicate");
        var between = await _manager.PostOkAsync<TransferItem>(Transfers + "/between-funds", transfer, Guid.NewGuid());
        Assert.Equal("Autumn meeting", between.Description);
        Assert.Equal(
            [
                ("3100", FundCode.Owner, 0L, 500_000L), ("1100", FundCode.Owner, 500_000L, 0L),
                ("3200", FundCode.ResidentOperating, 500_000L, 0L), ("1100", FundCode.ResidentOperating, 0L, 500_000L),
            ],
            (await LinesAsync(_manager, between.JournalEntryId)).OrderBy(l => l.Fund).ThenByDescending(l => l.Code));

        await _manager.PostOkAsync<TransferItem>($"{Transfers}/{between.Id}/reverse", Wrong, Guid.NewGuid());
        await _manager.PostOkAsync<TransferItem>($"{Transfers}/{moved.Id}/reverse", Wrong, Guid.NewGuid());
        var listed = await _manager.GetOkAsync<PagedList<TransferItem>>(Transfers);
        Assert.Equal([TransferKind.BetweenFunds, TransferKind.CashDeposit], listed.Items.Select(t => t.Kind));
        Assert.All(listed.Items, t => Assert.Equal("Wrong", t.Reversal!.Reason));
        Assert.Equal((0L, 4_000_000L), ((await MoneyAsync(_manager)).BankBalance, (await MoneyAsync(_manager)).CashBalance));
    }

    [Fact]
    public async Task The_same_money_does_not_move_twice_at_once_even_in_different_years()
    {
        await _manager.PostOkAsync<JournalEntryDetails>(Root + "/entries", new PostAdjustingEntryRequest(Last1404, "Cash found", [
            new AdjustingLine("1110", FundCode.Reserve, 100, 0), new AdjustingLine("4600", FundCode.Reserve, 0, 100)]), Guid.NewGuid());
        await OwnDetailsAsync(_host, _manager);
        await RecordAsync(_manager, (await NewExpenseAsync(_manager, 100, PaidFrom.Manager)) with { Date = Last1404 });

        var deposits = await Task.WhenAll(Enumerable.Range(0, 8).Select(i =>
            PostAsync(Transfers + "/cash-deposit", new DepositCashRequest(i % 2 == 0 ? Last1404 : Today, [new(FundCode.Reserve, 100)]))));
        Assert.Single(deposits, r => r.StatusCode == HttpStatusCode.OK);
        var paid = await Task.WhenAll(Enumerable.Range(0, 8).Select(i =>
            PostAsync(Reimbursements, Reimburse(100) with { Date = i % 2 == 0 ? Last1404 : Today })));
        Assert.Single(paid, r => r.StatusCode == HttpStatusCode.OK);
        Array.ForEach([.. deposits, .. paid], r => r.Dispose());

        var money = await MoneyAsync(_manager);
        Assert.Equal((0L, 0L), (money.CashBalance, money.OwedToManagers));
    }

    [Fact]
    [Trait("AC", "R-0028.FR-7")]
    public async Task Records_of_a_block_count_for_the_block_and_the_shortage_is_a_warning()
    {
        Assert.Empty((await MoneyAsync(_manager)).Blocks);
        var blocks = await _manager.PostOkAsync<IReadOnlyList<BlockItem>>("buildings/sample-tower/blocks/divide", new DivideBuildingRequest("A", "B", []));
        var (a, b) = (blocks[0].Id, blocks[1].Id);
        var income = await ReceiveAsync(_manager, 1_000, MoneyAccountKind.Bank, block: a);
        Assert.Equal("A", income.Block!.Name);
        await ReceiveAsync(_manager, 5_000, MoneyAccountKind.Bank);

        var recorded = await _manager.PostOkAsync<RecordExpenseResponse>(ExpensesPath, (await NewExpenseAsync(_manager, 1_200)) with { BlockId = a }, Guid.NewGuid());
        Assert.Contains(new ExpenseWarning(ExpenseWarningKind.BlockShort, 200), recorded.Warnings);
        var left = Assert.Single((await MoneyAsync(_manager)).Blocks);
        Assert.Equal((a, 1_000L, 1_000L, 1_200L, -200L), (left.Block.Id, left.Charged, left.Collected, left.Spent, left.Left));

        Assert.Equal(1, (await ListAsync($"?blockId={a}")).Total);
        Assert.Equal(0, (await ListAsync("?wholeBuilding=true")).Total);
        Assert.Empty((await _manager.GetOkAsync<PagedList<OtherIncomeItem>>($"{IncomePath}?blockId={b}")).Items);
        Assert.Single((await _manager.GetOkAsync<PagedList<OtherIncomeItem>>($"{IncomePath}?wholeBuilding=true&fiscalYearId={await YearIdAsync(_manager, "1405")}")).Items);
        await _manager.PostOkAsync<OtherIncomeItem>($"{IncomePath}/{income.Id}/reverse", Wrong, Guid.NewGuid());
        Assert.Equal((0L, -1_200L), ((await MoneyAsync(_manager)).Blocks[0].Charged, (await MoneyAsync(_manager)).Blocks[0].Left));
    }

    [Fact]
    public async Task Other_income_takes_only_accounts_nothing_else_posts_to()
    {
        var charges = (await _manager.GetOkAsync<AccountsResponse>(Root + "/accounts")).Items.Single(a => a.Code == "4100").Id;

        await AssertFieldsAsync(
            await PostAsync(IncomePath, new RecordOtherIncomeRequest(Today, charges, FundCode.Owner, 100, "Rent", MoneyAccountKind.Bank)), "accountId: ledger.account_not_allowed");
    }

    [Fact]
    public async Task Cost_categories_start_with_fourteen_and_a_used_one_keeps_its_accounts()
    {
        var all = await _manager.GetOkAsync<IReadOnlyList<CostCategoryItem>>(Categories);
        Assert.Equal(14, all.Count);
        var repairs = all.Single(c => c.NameEn == "Minor repairs");
        var change = new SaveCostCategoryRequest(
            repairs.NameFa, "Small repairs", PayerRole.Resident, FundCode.ResidentOperating, repairs.IncomeAccount!.Id, repairs.ExpenseAccount!.Id, VacancyTreatment.Percentage, 50);
        await RecordAsync(_manager, await NewExpenseAsync(_manager, 100));

        await AssertRefusedAsync(await _manager.PostAsync($"{Categories}/{repairs.Id}/update", change with { Fund = FundCode.Owner }), HttpStatusCode.Conflict, "charges.category_in_use");
        var changed = (await _manager.PostOkAsync<IReadOnlyList<CostCategoryItem>>($"{Categories}/{repairs.Id}/update", change)).Single(c => c.Id == repairs.Id);
        Assert.True(changed is { NameEn: "Small repairs", Vacancy: VacancyTreatment.Percentage, VacancyPercent: 50, IsInUse: true });

        var swapped = change with { NameFa = "تازه", NameEn = "New", IncomeAccountId = repairs.ExpenseAccount.Id, ExpenseAccountId = repairs.IncomeAccount.Id };
        await AssertFieldsAsync(await _manager.PostAsync(Categories, swapped), "incomeAccountId: ledger.account_not_allowed", "expenseAccountId: ledger.account_not_allowed");
        await AssertFieldsAsync(await _manager.PostAsync(Categories, change with { NameEn = "New" }), "nameFa: charges.category_name_taken");
        Assert.Equal(15, (await _manager.PostOkAsync<IReadOnlyList<CostCategoryItem>>(Categories, change with { NameFa = "تازه", NameEn = "New" })).Count);

        await _manager.PostOkAsync<IReadOnlyList<CostCategoryItem>>($"{Categories}/{repairs.Id}/deactivate", null);
        var refused = new RecordExpenseRequest(Today, repairs.Id, FundCode.ResidentOperating, 5, "Pipe", PaidFrom.Bank, PayeeName: "Plumber");
        await AssertFieldsAsync(await PostAsync(ExpensesPath, refused), "categoryId: charges.category_not_offered");
        await _manager.PostOkAsync<IReadOnlyList<CostCategoryItem>>($"{Categories}/{repairs.Id}/activate", null);
        await RecordAsync(_manager, refused);
    }

    private static ReverseRecordRequest Wrong => new(Today, "Wrong");

    private static ReimburseManagerRequest Reimburse(long amount) => new(Today, [new(FundCode.ResidentOperating, amount)], MoneyAccountKind.Bank);

    private static (int, long) Totals(ExpenseList list) => (list.Total, list.TotalAmount);

    private Task<HttpResponseMessage> PostAsync(string path, object body) => _manager.PostAsync(path, body, idempotencyKey: Guid.NewGuid());

    private Task<ExpenseList> ListAsync(string query) => _manager.GetOkAsync<ExpenseList>(ExpensesPath + query);

    private async Task<(long Bank, long Owed)> BankAndOwedAsync()
    {
        var money = await MoneyAsync(_manager);
        return (money.BankBalance, money.OwedToManagers);
    }
}
