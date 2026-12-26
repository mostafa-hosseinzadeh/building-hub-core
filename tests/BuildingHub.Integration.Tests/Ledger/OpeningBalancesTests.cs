using System.Net;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.Rules;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Domain.Access;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static BuildingHub.Integration.Tests.Charges.ChargeData;
using static BuildingHub.Integration.Tests.Ledger.LedgerData;
using static BuildingHub.Integration.Tests.People.PeopleData;
using static BuildingHub.Integration.Tests.Treasury.TreasuryData;
using LoginOutcome = BuildingHub.Contracts.Access.LoginOutcome;
using ObligationKind = BuildingHub.Domain.Charges.ObligationKind;

namespace BuildingHub.Integration.Tests.Ledger;

/// <summary>The start of the books with opening balances (R-0032), on 15 Mehr 1405. The host checks the whole ledger when it
/// is disposed (R-0032 NFR-1).</summary>
public sealed class OpeningBalancesTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Opening = Root + "/opening-balances";
    private const string Settings = BuildingRoot + "/settings";
    private static readonly DateOnly Mehr15Of1405 = new(2026, 10, 7);
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private AppHost _host = null!;
    private ApiClient _manager = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await NotStartedAsync(database);
        _manager = await ManagerAsync(_host);
        await StartOnAsync(Mehr15Of1405);
    }

    public async ValueTask DisposeAsync()
    {
        _manager.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    [Trait("AC", "R-0032.AC-1")]
    [Trait("NFR", "R-0032.NFR-1")]
    public async Task Confirming_posts_one_balanced_entry_per_fund_and_makes_the_debts()
    {
        var home = await HomeAsync(_manager, "1");
        var other = await HomeAsync(_manager, "2");
        await AddAccountAsync(_host, _manager);
        var figures = new OpeningFigures(
            [new(FundCode.ResidentOperating, 50_000_000, 2_000_000), new(FundCode.Reserve, 30_000_000, 0)],
            [new(home.Resident, 8_000_000, OwedSince: Mehr15Of1405.AddDays(-60)), new(home.Owner, 600_000)],
            [new(other.Resident, 1_000_000)],
            [new(FundCode.ResidentOperating, 4_000_000)]);

        var draft = await SaveAsync(figures);
        Assert.Equal((OpeningBalancesStatus.Draft, 80_000_000L, 0L), (draft.Status, draft.BankBuildingBalance, draft.BankDifference));
        Assert.Equal(
            [new(FundCode.Owner, 0, 0, 600_000, 0, 0, 600_000, null), new(FundCode.ResidentOperating, 50_000_000, 2_000_000, 8_000_000, 1_000_000, 4_000_000, 55_000_000, null),
                new OpeningFundItem(FundCode.Reserve, 30_000_000, 0, 0, 0, 0, 30_000_000, null)],
            draft.Funds);
        Assert.Equal(0, await _host.WithDbAsync(db => db.JournalEntries.CountAsync(_token)));

        var key = Guid.NewGuid();
        var request = new ConfirmOpeningBalancesRequest(draft.Fingerprint, Code);
        var started = await _manager.PostOkAsync<OpeningBalancesResponse>(Opening + "/confirm", request, key);

        Assert.Equal((OpeningBalancesStatus.Confirmed, "Sample Manager"), (started.Status, started.ConfirmedBy));
        Assert.Equal(["1", "1"], started.Debts.Select(d => d.Apartment));
        Assert.Equal(["Owner 1"], started.Debts.Single(d => d.TenureId == home.Owner).Payers);
        Assert.Equal((4_000_000L, "Sample Manager"), (started.OwedToManagers[0].Amount, started.OwedToManagers[0].Manager));
        Assert.Equal(
            [("1100", 50_000_000L, 0L), ("1110", 2_000_000L, 0L), ("1200", 8_000_000L, 0L), ("2100", 0L, 1_000_000L), ("2200", 0L, 4_000_000L), ("3900", 0L, 55_000_000L)],
            (await LinesAsync(_manager, EntryOf(started, FundCode.ResidentOperating))).Select(l => (l.Code, l.Debit, l.Credit)));
        Assert.Equal([("1210", 600_000L, 0L), ("3900", 0L, 600_000L)], (await LinesAsync(_manager, EntryOf(started, FundCode.Owner))).Select(l => (l.Code, l.Debit, l.Credit)));
        var entry = await _manager.GetOkAsync<JournalEntryDetails>($"{Root}/entries/{EntryOf(started, FundCode.Reserve)}");
        Assert.Equal((Mehr15Of1405, JournalEntryKind.Opening, false), (entry.Date, entry.Kind, entry.CanReverse));
        Assert.Equal(
            [(home.Owner, 600_000L, Mehr15Of1405), (home.Resident, 8_000_000L, Mehr15Of1405.AddDays(-60))],
            (await DebtsAsync()).Select(d => (d.TenureId, d.AmountRials, d.DueDate)));

        var balance = await _manager.GetOkAsync<TrialBalanceResponse>($"{Root}/trial-balance?from={Mehr15Of1405:yyyy-MM-dd}&to={Today:yyyy-MM-dd}");
        Assert.Equal(balance.Items.Sum(i => i.Debit), balance.Items.Sum(i => i.Credit));
        var account = Assert.Single(await _manager.GetOkAsync<IReadOnlyList<BankAccountItem>>(Accounts));
        Assert.Equal((Mehr15Of1405, 80_000_000L), (account.ActiveFrom, account.Balance));
        Assert.True(await AuditedAsync(_host, "ledger.books_started"));

        // A repeat with the key changes nothing, and the books start once.
        Assert.Equal(started.ConfirmedAt, (await _manager.PostOkAsync<OpeningBalancesResponse>(Opening + "/confirm", request, key)).ConfirmedAt);
        await AssertRefusedAsync(await ConfirmRawAsync(started.Fingerprint), HttpStatusCode.Conflict, "ledger.books_started");
        await AssertRefusedAsync(await _manager.PostAsync(Opening + "/draft", figures), HttpStatusCode.Conflict, "ledger.books_started");
        await AssertFieldsAsync(await _manager.PostAsync(Settings, SettingsFrom(Mehr15Of1405.AddDays(1))), "goLiveDate: building.already_live");
    }

    [Fact]
    [Trait("AC", "R-0032.AC-2")]
    public async Task The_funds_money_in_the_bank_has_to_be_the_buildings_part()
    {
        // Money in the bank needs an account first.
        var draft = await SaveAsync(Money(79_000_000));
        Assert.Equal((null, -79_000_000L), (draft.BankBuildingBalance, draft.BankDifference));
        await AssertRefusedAsync(await ConfirmRawAsync(draft.Fingerprint), HttpStatusCode.Conflict, "treasury.bank_account_required");

        await AddAccountAsync(_host, _manager);
        Assert.Equal(1_000_000, (await GetAsync()).BankDifference);
        using var refused = await ConfirmRawAsync(draft.Fingerprint);
        var problem = await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Conflict, "ledger.opening_bank_differs");
        Assert.Equal(1_000_000, problem.GetProperty("difference").GetInt64());
        Assert.Equal(OpeningBalancesStatus.Draft, (await GetAsync()).Status);
        Assert.Equal(0, await _host.WithDbAsync(db => db.JournalEntries.CountAsync(_token)));
    }

    [Fact]
    [Trait("AC", "R-0032.AC-3")]
    [Trait("AC", "R-0032.AC-4")]
    public async Task The_initial_period_ends_with_its_year_and_nothing_is_recorded_before_it()
    {
        await ConfirmAsync();

        var years = await _manager.GetOkAsync<FiscalYearsResponse>(Root + "/fiscal-years");
        var initial = Assert.Single(years.Items);
        Assert.Equal(("1405", Mehr15Of1405, Last1405, true, false), (initial.Label, initial.StartDate, initial.EndDate, initial.IsInitial, initial.IsGap));
        await PostAsync(_manager, Cash(First1406));
        years = await _manager.GetOkAsync<FiscalYearsResponse>(Root + "/fiscal-years");
        Assert.Equal((First1406, false, false), (years.Items[0].StartDate, years.Items[0].IsInitial, years.Items[0].IsGap));

        var expense = await NewExpenseAsync(_manager, 100, PaidFrom.CashBox);
        await AssertRefusedAsync(
            await _manager.PostAsync(ExpensesPath, expense with { Date = Mehr15Of1405.AddDays(-1) }, idempotencyKey: Guid.NewGuid()), HttpStatusCode.BadRequest, "ledger.no_fiscal_year");
        await RecordAsync(_manager, expense with { Date = Mehr15Of1405 });
    }

    [Fact]
    [Trait("AC", "R-0032.AC-6")]
    public async Task Nothing_financial_is_recorded_before_the_books_start()
    {
        await HomeAsync(_manager, "1");
        var draft = await DraftAsync(_manager, new SaveChargeLine(await CategoryAsync(_manager, "Water"), 1_000_000, Settings: Split(SplitMethod.Equal)));
        var preview = await PreviewAsync(_manager, draft.Charge.Id);
        var income = (await _manager.GetOkAsync<AccountsResponse>(Root + "/accounts")).Items.Single(a => a.Code == "4600").Id;
        var year = await YearIdAsync(_manager, "1405");

        foreach (var (path, body) in new (string, object)[]
        {
            ($"{Batches}/{draft.Charge.Id}/issue", new IssueChargeRequest(preview.Fingerprint, Today)),
            (ExpensesPath, await NewExpenseAsync(_manager, 100, PaidFrom.CashBox)),
            (IncomePath, new RecordOtherIncomeRequest(Today, income, FundCode.ResidentOperating, 100, "Antenna rent", MoneyAccountKind.CashBox)),
            (Transfers + "/cash-deposit", new DepositCashRequest(Today, [new(FundCode.ResidentOperating, 100)])),
            (Root + "/entries", Cash(Today)),
            ($"{Root}/fiscal-years/{year}/close", new CloseFiscalYearRequest(Code)),
        })
        {
            await AssertRefusedAsync(await _manager.PostAsync(path, body, idempotencyKey: Guid.NewGuid()), HttpStatusCode.Conflict, "ledger.books_not_started");
        }

        Assert.Empty(await DebtsAsync());
        await ConfirmAsync();
        await IssueAsync(_manager, draft.Charge.Id);
    }

    [Fact]
    public async Task The_draft_is_checked_and_confirmed_only_as_it_was_shown()
    {
        var home = await HomeAsync(_manager, "1");
        var late = await TenureAsync(_manager, new CreateTenureRequest(
            (await HomeAsync(_manager, "2", lived: false)).Id, TenureKind.Residency, Mehr15Of1405.AddDays(1), null, null, null));

        await AssertFieldsAsync(
            await _manager.PostAsync(Opening + "/draft", new OpeningFigures(
                [new(FundCode.Owner, -1, 0), new((FundCode)9, 1, 1)],
                [new(999_999, 1), new(late, 1), new(home.Resident, 1, OwedSince: Mehr15Of1405.AddDays(1))],
                [new(home.Resident, 0)],
                [new(FundCode.Owner, 1, 999_999)])),
            "money[1].fund: validation.invalid_format",
            "debts[0].tenureId: validation.unknown_reference",
            "debts[1].tenureId: validation.out_of_range",
            "owedToManagers[0].managementTermId: validation.unknown_reference",
            "money[0].bank: validation.out_of_range",
            "debts[2].owedSince: validation.out_of_range",
            "credits[0].amount: validation.must_be_positive");

        var shown = await SaveAsync(new OpeningFigures(null, [new(home.Resident, 100)], null, null));
        var saved = await SaveAsync(new OpeningFigures(null, [new(home.Resident, 200, OwedSince: Mehr15Of1405)], null, null));
        await AssertRefusedAsync(await ConfirmRawAsync(shown.Fingerprint), HttpStatusCode.Conflict, "ledger.opening_balances_changed");
        await AssertFieldsAsync(await ConfirmRawAsync(saved.Fingerprint, "not-a-code"), "totpCode: access.totp_invalid");

        // The start day moves the initial period; figures of a later day stop the start, and so does a day ahead.
        await StartOnAsync(First1405);
        var moved = await GetAsync();
        Assert.Equal((First1405, Last1405), (moved.StartDate, moved.PeriodEnd));
        await AssertFieldsAsync(await ConfirmRawAsync(moved.Fingerprint), "startDate: validation.out_of_range");
        await StartOnAsync(Today.AddDays(1));
        await AssertFieldsAsync(await ConfirmRawAsync((await GetAsync()).Fingerprint), "startDate: validation.out_of_range");
    }

    [Fact]
    public async Task Another_first_month_of_the_fiscal_year_ends_the_initial_period_before_it()
    {
        await AssertRefusedAsync(
            await _manager.PostAsync(Root + "/fiscal-years/start", new ChangeFiscalYearStartRequest(1, 1)), HttpStatusCode.Conflict, "ledger.start_unchanged");

        // From 1 Dey on.
        var years = await _manager.PostOkAsync<FiscalYearsResponse>(Root + "/fiscal-years/start", new ChangeFiscalYearStartRequest(10, 1));

        var initial = Assert.Single(years.Items);
        Assert.Equal((Mehr15Of1405, Today, true), (initial.StartDate, initial.EndDate, initial.IsInitial));
        Assert.Equal((new FiscalYearStart(10, 1), (PlannedFiscalYearStart?)null), (years.Start, years.PlannedStart));
    }

    [Fact]
    public async Task A_correction_reverses_and_reposts_only_the_funds_it_changes()
    {
        var home = await HomeAsync(_manager, "1");
        await AddAccountAsync(_host, _manager);
        var figures = Money(80_000_000) with { Debts = [new(home.Resident, 3_000_000), new(home.Owner, 500)] };
        await SaveAsync(figures);
        var started = await ConfirmAsync();

        // The debt was 2,000,000 and is owed for longer; the building's part of the bank was 81,000,000.
        var corrected = figures with { Money = [new(FundCode.ResidentOperating, 81_000_000, 0)], Debts = [new(home.Resident, 2_000_000, OwedSince: First1405), new(home.Owner, 500)] };
        var request = new CorrectOpeningBalancesRequest(corrected, "Found a receipt", started.Fingerprint, Code);
        using (var refused = await CorrectRawAsync(request))
        {
            Assert.Equal(-1_000_000, (await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Conflict, "ledger.opening_bank_differs")).GetProperty("difference").GetInt64());
        }

        await AssertFieldsAsync(await CorrectRawAsync(request with { Reason = " ", BankBuildingBalance = -1 }), "reason: validation.required", "bankBuildingBalance: validation.out_of_range");
        await AssertRefusedAsync(await CorrectRawAsync(request with { Fingerprint = "old" }), HttpStatusCode.Conflict, "ledger.opening_balances_changed");
        var key = Guid.NewGuid();
        var after = await _manager.PostOkAsync<OpeningBalancesResponse>(Opening + "/correct", request with { BankBuildingBalance = 81_000_000, TotpCode = Code }, key);

        Assert.Equal(EntryOf(started, FundCode.Owner), EntryOf(after, FundCode.Owner));
        Assert.Equal((81_000_000L, 0L, 83_000_000L), (after.BankBuildingBalance, after.BankDifference, after.Funds.Single(f => f.Fund == FundCode.ResidentOperating).Balance));
        var old = await _manager.GetOkAsync<JournalEntryDetails>($"{Root}/entries/{EntryOf(started, FundCode.ResidentOperating)}");
        Assert.NotNull(old.ReversedBy);
        var entry = await _manager.GetOkAsync<JournalEntryDetails>($"{Root}/entries/{EntryOf(after, FundCode.ResidentOperating)}");
        Assert.Equal((Mehr15Of1405, "Found a receipt"), (entry.Date, entry.Description));
        Assert.Equal([(home.Owner, 500L, Mehr15Of1405), (home.Resident, 2_000_000L, First1405)], (await DebtsAsync()).Select(d => (d.TenureId, d.AmountRials, d.DueDate)));
        Assert.Equal(81_000_000, Assert.Single(await _manager.GetOkAsync<IReadOnlyList<BankAccountItem>>(Accounts)).Balance);
        Assert.Equal(["buildingBalance"], (await _manager.GetOkAsync<IReadOnlyList<BankAccountChange>>(TreasuryRoot + "/bank-account-changes"))[0].Fields);
        Assert.True(await AuditedAsync(_host, "ledger.opening_balances_corrected"));

        // The building's part is corrected here only, or it would no longer be what the funds have.
        var account = await AccountAsync(_host, _manager);
        await AssertFieldsAsync(await _manager.PostAsync($"{Accounts}/{Assert.Single(await AccountsAsync()).Id}/update", account), "buildingBalance: ledger.books_started");

        // Taking a debt back cancels it, and the entry of a fund without figures is only reversed.
        var last = await CorrectAsync(after, corrected with { Debts = null });
        Assert.DoesNotContain(last.Funds, f => f.Fund == FundCode.Owner);
        Assert.Empty(await DebtsAsync());
    }

    [Fact]
    public async Task Paid_debts_and_managers_are_not_corrected_below_what_was_paid()
    {
        var home = await HomeAsync(_manager, "1");
        await OwnDetailsAsync(_host, _manager);
        var figures = new OpeningFigures([new(FundCode.ResidentOperating, 0, 1_000)], [new(home.Resident, 300)], null, [new(FundCode.ResidentOperating, 500)]);
        await SaveAsync(figures);
        var started = await ConfirmAsync();
        await _manager.PostOkAsync<ReimbursementDetails>(
            Reimbursements, new ReimburseManagerRequest(Today, [new(FundCode.ResidentOperating, 400)], MoneyAccountKind.CashBox), Guid.NewGuid());

        await AssertFieldsAsync(
            await CorrectRawAsync(started, figures with { OwedToManagers = [new(FundCode.ResidentOperating, 399)] }), "figures.owedToManagers[0].amount: treasury.more_than_owed");
        await AssertFieldsAsync(await CorrectRawAsync(started, figures with { OwedToManagers = null }), "figures.owedToManagers: treasury.more_than_owed");

        // Payments come in M4.
        await PayAsync(200);
        await AssertFieldsAsync(await CorrectRawAsync(started, figures with { Debts = [new(home.Resident, 199)] }), "figures.debts[0].amount: ledger.opening_debt_paid");
        using (var refused = await CorrectRawAsync(started, figures with { Debts = null }))
        {
            var error = (await ApiClient.AssertProblemAsync(refused, HttpStatusCode.BadRequest, "validation.invalid_request")).GetProperty("errors")[0];
            Assert.Equal(("figures.debts", "ledger.opening_debt_paid", "1"), (error.GetProperty("field").GetString(), error.GetProperty("code").GetString(), error.GetProperty("apartments")[0].GetString()));
        }

        await PayAsync(0);
        var after = await CorrectAsync(started, figures with { Debts = [new(home.Resident, 200)], OwedToManagers = [new(FundCode.ResidentOperating, 400)] });
        Assert.Equal((200L, 400L), (after.Debts[0].Amount, after.OwedToManagers[0].Amount));

        Task<int> PayAsync(long rials) => _host.WithDbAsync(db => db.Database.ExecuteSqlAsync($"""UPDATE "Charges"."Obligation" SET "PaidAmount" = {rials}""", _token));
    }

    [Fact]
    public async Task A_closed_initial_period_is_not_corrected()
    {
        await SaveAsync(Money(0, 700));
        await ConfirmAsync();
        _host.Clock.Advance(TimeSpan.FromDays(100));
        using var later = await ManagerAsync(_host);
        await CloseAsync(_host, later, await YearIdAsync(later, "1405"));

        var closed = await later.GetOkAsync<OpeningBalancesResponse>(Opening);

        Assert.Equal(OpeningBalancesStatus.Closed, closed.Status);
        await AssertRefusedAsync(
            await later.PostAsync(Opening + "/correct", new CorrectOpeningBalancesRequest(Money(0, 800), "Late", closed.Fingerprint, Code), idempotencyKey: Guid.NewGuid()),
            HttpStatusCode.Conflict,
            "ledger.period_closed");
    }

    [Fact]
    [Trait("AC", "R-0032.AC-5")]
    public async Task Payers_see_their_own_opening_debt_and_what_a_correction_changed()
    {
        // The resident of apartment 5 also owns apartment 6; a co-owner of apartment 6 left apartment 5 before the start.
        var resident = await PersonAsync(_manager, "Sample Resident", "0912 000 0501");
        var coOwner = await PersonAsync(_manager, "Sample Co-owner", "0912 000 0502");
        var five = await HomeAsync(_manager, "5", lived: false);
        var before = await TenureAsync(_manager, Residency(five.Id, First1403, First1405.AddDays(-1), coOwner));
        var residency = await TenureAsync(_manager, Residency(five.Id, First1405, null, resident));
        var six = (await HomeAsync(_manager, "7")).Resident;
        var ownership = await TenureAsync(_manager, Ownership(await ApartmentAsync(_host, "6"), First1403, new CoOwnerShare(resident, 50), new CoOwnerShare(coOwner, 50)));
        await AccountForAsync(_host, resident, "09120000501", StaffAccounts.Password);
        await AccountForAsync(_host, coOwner, "09120000502", StaffAccounts.Password);
        var first = await SignInAsync("09120000501");
        var second = await SignInAsync("09120000502");

        var figures = new OpeningFigures(
            [new(FundCode.ResidentOperating, 0, 100)],
            [new(residency, 3_000_000, OwedSince: First1405), new(before, 700), new(six, 900)],
            [new(ownership, 1_000)],
            null);
        await SaveAsync(figures);
        Assert.Empty((await OwnAsync(first)).Items);

        var started = await ConfirmAsync();
        var own = await OwnAsync(first);
        Assert.Equal(Mehr15Of1405, own.StartDate);
        Assert.Equal(
            [
                new(residency, five.Id, OwnOpeningKind.Debt, FundCode.ResidentOperating, 3_000_000, 0, First1405, null),
                own.Items[1] with { TenureId = ownership, Kind = OwnOpeningKind.Credit, Fund = FundCode.Owner, Amount = 1_000, OwedSince = null, Correction = null },
            ],
            own.Items);
        Assert.Equal([(before, 700L), (ownership, 1_000L)], (await OwnAsync(second)).Items.Select(i => (i.TenureId, i.Amount)));
        Assert.Empty((await OwnAsync(_manager)).Items);
        await AssertRefusedAsync(await first.GetAsync(Opening), HttpStatusCode.Forbidden, "access.forbidden_role");

        // The debt of the resident is corrected; the debt of the one before, in the same fund, is not.
        await NextDayAsync();
        var corrected = figures with { Debts = [new(residency, 2_500_000, OwedSince: First1405), new(before, 700), new(six, 900), new(ownership, 50, FundCode.Reserve)] };
        var after = await CorrectAsync(started, corrected);
        own = await OwnAsync(first);
        Assert.Equal((2_500_000L, new OpeningCorrection(Today.AddDays(1), 3_000_000)), (own.Items[0].Amount, own.Items[0].Correction));
        Assert.Equal((FundCode.Reserve, 50L, new OpeningCorrection(Today.AddDays(1), 0)), (own.Items[1].Fund, own.Items[1].Amount, own.Items[1].Correction));
        Assert.Null(own.Items[2].Correction);
        Assert.Null((await OwnAsync(second)).Items[0].Correction);

        // A later correction of others keeps what is told, and figures taken back are 0.
        await NextDayAsync();
        after = await CorrectAsync(after, corrected with { Money = [new(FundCode.ResidentOperating, 0, 200)] });
        Assert.Equal(new OpeningCorrection(Today.AddDays(1), 3_000_000), (await OwnAsync(first)).Items[0].Correction);
        await CorrectAsync(after, corrected with { Debts = [new(before, 700)], Credits = null });
        own = await OwnAsync(first);
        Assert.Equal([2_500_000L, 50L, 1_000L], own.Items.Select(i => i.Correction!.Before));
        Assert.All(own.Items, i => Assert.Equal((0L, (DateOnly?)null, Today.AddDays(2)), (i.Amount, i.OwedSince, i.Correction!.Date)));

        first.Dispose();
        second.Dispose();

        // The sessions do not last that long.
        async Task NextDayAsync()
        {
            _host.Clock.Advance(TimeSpan.FromDays(1));
            Array.ForEach([_manager, first, second], c => c.Dispose());
            _manager = await ManagerAsync(_host);
            first = await SignInAsync("09120000501");
            second = await SignInAsync("09120000502");
        }

        async Task<ApiClient> SignInAsync(string phone)
        {
            var client = _host.CreateClient();
            Assert.Equal(LoginOutcome.SignedIn, await client.LoginAsync(phone, StaffAccounts.Password));
            return client;
        }

        static Task<OwnOpeningBalances> OwnAsync(ApiClient client) => client.GetOkAsync<OwnOpeningBalances>(Opening + "/own");
    }

    [Fact]
    public async Task Two_confirmations_at_once_start_the_books_once()
    {
        var draft = await SaveAsync(Money(0, 700));

        var answers = await Task.WhenAll(ConfirmRawAsync(draft.Fingerprint), ConfirmRawAsync(draft.Fingerprint));

        Assert.Single(answers, a => a.StatusCode == HttpStatusCode.OK);
        Array.ForEach(answers, a => a.Dispose());
        Assert.Equal(1, await _host.WithDbAsync(db => db.JournalEntries.CountAsync(_token)));
    }

    [Fact]
    public async Task The_manager_starts_the_books_the_auditor_and_the_administrator_read_and_others_see_nothing()
    {
        await StaffAccounts.CreateAsync(_host, "auditor", Role.Auditor);
        await StaffAccounts.CreateAsync(_host, "plainuser", null);
        using var auditor = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        using var plain = await StaffAccounts.SignInAsync(_host, "plainuser", StaffAccounts.Password);
        using var anonymous = _host.CreateClient();

        foreach (var (client, status) in new[]
        {
            (_manager, HttpStatusCode.OK), (auditor, HttpStatusCode.OK), (admin, HttpStatusCode.OK), (plain, HttpStatusCode.NotFound), (anonymous, HttpStatusCode.Unauthorized),
        })
        {
            using var response = await client.GetAsync(Opening);
            Assert.Equal(status, response.StatusCode);
            using var own = await client.GetAsync(Opening + "/own");
            Assert.Equal(status, own.StatusCode);
        }

        var fingerprint = (await GetAsync()).Fingerprint;
        foreach (var (path, body) in new (string, object)[]
        {
            ("/draft", Money(0, 1)),
            ("/confirm", new ConfirmOpeningBalancesRequest(fingerprint, "000000")),
            ("/correct", new CorrectOpeningBalancesRequest(Money(0, 1), "Reason", fingerprint, "000000")),
        })
        {
            await AssertRefusedAsync(await auditor.PostAsync(Opening + path, body, idempotencyKey: Guid.NewGuid()), HttpStatusCode.Forbidden, "access.forbidden_role");
            await AssertRefusedAsync(await admin.PostAsync(Opening + path, body, idempotencyKey: Guid.NewGuid()), HttpStatusCode.Forbidden, "tenancy.building_read_only");
            await AssertRefusedAsync(await plain.PostAsync(Opening + path, body, idempotencyKey: Guid.NewGuid()), HttpStatusCode.NotFound, "tenancy.building_not_found");
        }

        foreach (var path in new[] { "/confirm", "/correct" })
        {
            await AssertRefusedAsync(await _manager.PostAsync(Opening + path, new { }), HttpStatusCode.BadRequest, "idempotency.key_required");
        }

        await AssertRefusedAsync(await CorrectRawAsync(await GetAsync(), Money(0, 1)), HttpStatusCode.Conflict, "ledger.books_not_started");
    }

    private string Code => StaffAccounts.TotpCode(_host, "manager");

    private static OpeningFigures Money(long bank, long cashBox = 0) => new([new(FundCode.ResidentOperating, bank, cashBox)], null, null, null);

    private static PostAdjustingEntryRequest Cash(DateOnly date) =>
        new(date, "Income", [new AdjustingLine("1110", FundCode.Owner, 100, 0), new AdjustingLine("4600", FundCode.Owner, 0, 100)]);

    private static long EntryOf(OpeningBalancesResponse opening, FundCode fund) => opening.Funds.Single(f => f.Fund == fund).JournalEntryId!.Value;

    private static UpdateBuildingSettingsRequest SettingsFrom(DateOnly day) => new("Sample Tower", null, null, day, CurrencyUnit.Irt, DigitStyle.Western);

    private Task<BuildingResponse> StartOnAsync(DateOnly day) => _manager.PostOkAsync<BuildingResponse>(Settings, SettingsFrom(day));

    private Task<OpeningBalancesResponse> GetAsync() => _manager.GetOkAsync<OpeningBalancesResponse>(Opening);

    private Task<OpeningBalancesResponse> SaveAsync(OpeningFigures figures) => _manager.PostOkAsync<OpeningBalancesResponse>(Opening + "/draft", figures);

    private async Task<OpeningBalancesResponse> ConfirmAsync() => await _manager.PostOkAsync<OpeningBalancesResponse>(
        Opening + "/confirm", new ConfirmOpeningBalancesRequest((await GetAsync()).Fingerprint, Code), Guid.NewGuid());

    private Task<HttpResponseMessage> ConfirmRawAsync(string fingerprint, string? code = null) =>
        _manager.PostAsync(Opening + "/confirm", new ConfirmOpeningBalancesRequest(fingerprint, code ?? Code), idempotencyKey: Guid.NewGuid());

    private Task<OpeningBalancesResponse> CorrectAsync(OpeningBalancesResponse shown, OpeningFigures figures) => _manager.PostOkAsync<OpeningBalancesResponse>(
        Opening + "/correct", new CorrectOpeningBalancesRequest(figures, "Wrong", shown.Fingerprint, Code), Guid.NewGuid());

    private Task<HttpResponseMessage> CorrectRawAsync(OpeningBalancesResponse shown, OpeningFigures figures) =>
        CorrectRawAsync(new CorrectOpeningBalancesRequest(figures, "Wrong", shown.Fingerprint, Code));

    private Task<HttpResponseMessage> CorrectRawAsync(CorrectOpeningBalancesRequest request) =>
        _manager.PostAsync(Opening + "/correct", request with { TotpCode = Code }, idempotencyKey: Guid.NewGuid());

    private Task<IReadOnlyList<BankAccountItem>> AccountsAsync() => _manager.GetOkAsync<IReadOnlyList<BankAccountItem>>(Accounts);

    private Task<List<Domain.Charges.Obligation>> DebtsAsync() => _host.WithDbAsync(db => db.Obligations.AsNoTracking()
        .Where(o => o.Kind == ObligationKind.Opening && !o.IsCancelled).OrderBy(o => o.TenureId).ToListAsync(_token));
}
