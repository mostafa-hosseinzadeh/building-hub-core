using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Files;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.Rules;
using BuildingHub.Contracts.Treasury;

namespace BuildingHub.Web.Client.Tests;

/// <summary>Synthetic money, payees and expenses of the sample building. The bank numbers use the bank code 099, which no
/// bank has.</summary>
internal static class TreasurySamples
{
    public const string InBuilding = "buildings/sample-tower/";
    public const string Iban = "IR590990000000000100200301";

    public static readonly DateOnly Day = new(2026, 12, 1);
    public static readonly DateTimeOffset Moment = new(2026, 12, 1, 7, 0, 0, TimeSpan.Zero);

    public static readonly AccountItem[] Accounts =
    [
        new(1, "4210", "سهم آب", "Water recovery", AccountType.Income, true, true, 0),
        new(2, "4500", "افزودهٔ پوشش کسری", "Collection buffer contributions", AccountType.Income, true, true, 0),
        new(3, "4600", "درآمدهای دیگر", "Other income", AccountType.Income, false, true, 0),
        new(4, "5100", "آب", "Water", AccountType.OperationalExpense, false, true, 0),
        new(5, "5700", "قدیمی", "Old", AccountType.OperationalExpense, false, false, 0),
        new(6, "6200", "تعمیرهای اساسی", "Major repairs", AccountType.CapitalExpense, false, true, 0),
        new(7, "6900", "بدهی‌های بخشیده", "Write-offs", AccountType.ExceptionalExpense, true, true, 0),
    ];

    public static readonly CostCategoryItem Water = new(
        1, "آب", "Water", PayerRole.Resident, FundCode.ResidentOperating, new(1, "4210", "سهم آب", "Water recovery", AccountType.Income),
        new(4, "5100", "آب", "Water", AccountType.OperationalExpense), VacancyTreatment.None, null, true, false);

    public static readonly CostCategoryItem Repairs = new(
        2, "تعمیرهای اساسی", "Major repairs", PayerRole.Owner, FundCode.Owner, null, new(6, "6200", "تعمیرهای اساسی", "Major repairs", AccountType.CapitalExpense), VacancyTreatment.Full, null, true, true);

    public static readonly ServiceCategoryItem Elevator = new(1, "سرویس آسانسور", "Elevator servicing");
    public static readonly ServiceCategoryItem Cleaning = new(2, "نظافت", "Cleaning");

    public static readonly PaymentDetailItem Default = new(11, BankNumberKind.Iban, Iban, "0301", null, "Sample Elevator Co.", true, false, []);
    public static readonly PaymentDetailItem Card = new(12, BankNumberKind.Card, "9999000000001234", "1234", null, "Bahman Farzi", false, true, [new(SameNumberOwner.Manager, 1, "Sample User")]);

    public static readonly ProviderDetails Company = new(
        new(7, PartyKind.Legal, null, null, "Sample Elevator Co.", "Sample Elevator Co.", null, null, null, false, false),
        "+982100000101", "1 Sample St.", [Elevator], [new("Bahman Farzi", "technician", "+989120000003")], [Default, Card]);

    public static readonly ProviderSummary CompanySummary = new(7, PartyKind.Legal, "Sample Elevator Co.", "+982100000101", [Elevator], new(BankNumberKind.Iban, Iban, "0301"));
    public static readonly ProviderSummary OtherCompany = new(8, PartyKind.Legal, "Sample Elevator", null, [Elevator], null);

    public static readonly BankItem Bank = new(1, "بانک نمونه", "Sample Bank", 1_000_000);

    public static readonly BankAccountItem BankAccount = new(
        21, Bank, new("0100200301", "0301"), new(Iban, "0301"), null, "Sample branch", "1234", ["Sample User"], 1_000_000, 111_000_000, 100_000_000, 10_000_000, Day, null, 100_000_000);

    public static readonly MoneyOverview Money = new(
        BankAccount, 100_000_000, 6_500_000, 2_000_000,
        [
            new(FundCode.Owner, 60_000_000, 0, 0),
            new(FundCode.ResidentOperating, 30_000_000, 6_500_000, 2_000_000),
            new(FundCode.Reserve, 10_000_000, 0, 0),
            new(FundCode.ShortfallCoverage, 0, 0, 0),
        ],
        []);

    public static readonly FileItem File = new(31, "invoice.pdf", "application/pdf", 1000);

    public static readonly ExpenseItem Pump = new(
        41, Day, new(2, "تعمیرهای اساسی", "Major repairs"), AccountType.CapitalExpense, FundCode.Owner, null, 12_000_000, "Pump repair", PaidFrom.Bank, 7, "Sample Elevator Co.",
        new(BankNumberKind.Iban, Iban, "0301", null, "Sample Elevator Co."), 0, 51, false);

    public static readonly OtherIncomeItem Antenna = new(
        61, Day, new(3, "4600", "درآمدهای دیگر", "Other income", AccountType.Income), FundCode.Owner, null, 15_000_000, "Antenna rent", MoneyAccountKind.Bank, [File], 62, null);

    public static readonly TransferItem Deposit = new(71, TransferKind.CashDeposit, Day, 8_200_000, "Shared cash", [new(FundCode.ResidentOperating, 8_200_000)], null, 72, null);

    public static readonly ManagerAccount Own = new(
        81, "Sample User", Moment, null, true, true, 2_000_000, [new(FundCode.ResidentOperating, 2_000_000)],
        [
            new(82, Day, JournalEntryKind.Expense, "Garage pipe", FundCode.ResidentOperating, 3_000_000, 0, 3_000_000, null, false),
            new(83, Day, JournalEntryKind.Reimbursement, "Half of it", FundCode.ResidentOperating, 0, 1_000_000, 2_000_000, 91, false),
        ]);

    public static readonly ManagerAccount Earlier = Own with { ManagementTermId = 80, ManagerName = "Earlier Manager", EndedAt = Moment, IsOwn = false, Owed = 0, OwedByFund = [], Lines = [] };

    public static readonly ManagerPaymentDetails OwnDetails = new(81, "Sample User", Moment, null, true, [Default with { HolderName = "Sample User" }]);

    public static readonly FiscalYearsResponse Years = new(
        [new(2, "1405", new(2026, 3, 21), new(2027, 3, 20), FiscalYearStatus.Open, false, true, 1, null, false, false)], new FiscalYearStart(1, 1), null);

    /// <summary>Everything the pages of money and spending read.</summary>
    public static FakeApi WithTreasury(this FakeApi api, BlockReference? block = null) => api
        .Json($"GET {InBuilding}ledger/accounts", new AccountsResponse(new(2026, 3, 21), new(2027, 3, 20), Day, Accounts))
        .Json($"GET {InBuilding}ledger/fiscal-years", Years)
        .Json($"GET {InBuilding}decisions", new DecisionItem[] { new(5, Day, DecisionSource.BuildingMeeting, "Summer meeting", 0, 0) })
        .Json($"GET {InBuilding}charges/cost-categories", new[] { Water, Repairs })
        .Json($"GET service-categories", new[] { Elevator, Cleaning })
        .Json($"GET {InBuilding}people/providers", new PagedList<ProviderSummary>([CompanySummary, OtherCompany], 1, 50, 2))
        .Json($"GET {InBuilding}people/providers/7", Company)
        .Json($"GET {InBuilding}people/manager-payment-details", new[] { OwnDetails })
        .Json($"GET {InBuilding}people/payment-detail-changes", Array.Empty<PaymentDetailChange>())
        .Json($"GET banks", new[] { Bank })
        .Json($"GET {InBuilding}treasury/money", block is null ? Money : Money with { Blocks = [new(block, FundCode.Owner, 25_000_000, 20_000_000, 15_000_000, 10_000_000)] })
        .Json($"GET {InBuilding}treasury/bank-accounts", new[] { BankAccount })
        .Json($"GET {InBuilding}treasury/bank-account-changes", Array.Empty<BankAccountChange>())
        .Json($"GET {InBuilding}treasury/transfers", new PagedList<TransferItem>([Deposit], 1, 20, 1))
        .Json($"GET {InBuilding}treasury/expenses", new ExpenseList([Pump with { Block = block }], 1, 50, 1, 12_000_000))
        .Json($"GET {InBuilding}treasury/expenses/41", new ExpenseDetails(Pump with { Block = block }, null, [], null))
        .Json($"GET {InBuilding}treasury/other-income", new PagedList<OtherIncomeItem>([Antenna with { Block = block }], 1, 50, 1))
        .Json($"GET {InBuilding}treasury/other-income/61", Antenna with { Block = block })
        .Json($"GET {InBuilding}treasury/manager-accounts", new[] { Own, Earlier });

    // Charges: apartment 1 pays half as it is vacant, and the resident of apartment 2 changed on Azar 11.
    public static readonly DateOnly AzarFirst = new(2026, 11, 22);
    public static readonly DateOnly AzarLast = new(2026, 12, 21);

    public static readonly RuleSettings FixedByDays = new(SplitMethod.Fixed, VacancyTreatment.Percentage, 50, Proration.DayBased, 0, 0);
    public static readonly RuleSettings ByResidents = new(SplitMethod.Residents, VacancyTreatment.None, null, Proration.DayBased, 10_000, 5);

    public static readonly RuleItem MonthlyRule = new(5, "شارژ ماهانه", "Monthly charge rule", RuleCategory.Financial,
        [new(9, 2, RuleVersionState.InForce, new(2026, 3, 21), null, null, "متن", null, FixedByDays, new RuleDecision(1, new(2026, 3, 11), DecisionSource.BuildingMeeting, "Meeting"), null, null)]);

    public static readonly RuleItem BlockRule = MonthlyRule with { Id = 6, NameEn = "Lift rule", Block = new(1, "A") };

    public static readonly CostCategoryItem Monthly = Water with { Id = 3, NameFa = "شارژ ماهانه", NameEn = "Monthly charge" };

    public static readonly ApartmentSummary[] Flats = [new(1, "1", 1, null, true, 80, 1, 0, 1), new(2, "2", 2, null, true, 120, 1, 0, 1)];

    /// <summary>A line as a draft has it: it names its rule, and no version yet.</summary>
    public static readonly ChargeLineItem MonthlyLine = new(
        101, new(3, "شارژ ماهانه", "Monthly charge"), PayerRole.Resident, FundCode.ResidentOperating, null, 3_000_000, new ChargeRuleReference(5, "شارژ ماهانه", "Monthly charge rule", null, null), null, null, [], [], null);

    public static readonly ChargeLineItem WaterLine = new(
        102, new(1, "آب", "Water"), PayerRole.Resident, FundCode.ResidentOperating, null, 7_400_000, null, ByResidents, 41, [1], [], null);

    public static readonly ChargeItem Draft = new(201, "Costs of Azar", AzarFirst, AzarLast, ChargeBatchState.Draft, true, [], null, null, null, null);
    public static readonly ChargeItem Issued = Draft with { State = ChargeBatchState.Issued, IssueDate = new(2026, 12, 22), DueDate = new(2027, 1, 1), Total = 12_300_000 };

    public static readonly ChargePreview Preview = new(
        "fingerprint-1",
        new ChargeTotals(12_300_000, 3, [new(FundCode.ResidentOperating, 11_929_500), new(FundCode.ShortfallCoverage, 370_500)]),
        [
            new(0, FixedByDays, new ChargeRuleReference(5, "شارژ ماهانه", "Monthly charge rule", 9, 2), 45, 4_500_000, 0, 0,
                [
                    new(1, "1", 301, TenureKind.Ownership, ["Ali Sample"], 15, [new(AzarFirst, AzarLast, 1, true)], 1_500_000, 0, 0),
                    new(2, "2", 302, TenureKind.Residency, ["Sara Sample"], 10, [new(AzarFirst, new(2026, 12, 1), 1, false)], 1_000_000, 0, 0),
                    new(2, "2", 303, TenureKind.Residency, ["Reza Sample"], 20, [new(new(2026, 12, 2), AzarLast, 1, false)], 2_000_000, 0, 0),
                ],
                []),
            new(1, ByResidents, null, 100, 7_400_000, 10_000, 370_500,
                [
                    new(2, "2", 302, TenureKind.Residency, ["Sara Sample"], 20, [new(AzarFirst, new(2026, 12, 1), 2, false)], 1_480_000, 0, 74_000),
                    new(2, "2", 303, TenureKind.Residency, ["Reza Sample"], 80, [new(new(2026, 12, 2), AzarLast, 4, false)], 5_920_000, 10_000, 296_500),
                ],
                [new ApartmentWithoutShare(1, "1", NoShareReason.Exempt)]),
        ],
        []);

    public static readonly RecurringChargeItem Recurring = new(
        401, "Monthly charge", true, [MonthlyLine], new(200, new(2026, 10, 23), new(2026, 11, 21)), [new(201, AzarFirst, AzarLast)], new(2026, 12, 22), new(2027, 1, 20));

    public static ChargeDetails DraftOf(params ChargeLineItem[] lines) => new(Draft, lines, null);

    public static ChargeDetails IssuedDetails(RecordReversal? reversal = null) => new(
        reversal is null ? Issued : Issued with { State = ChargeBatchState.Reversed },
        [MonthlyLine with { Settings = FixedByDays, Rule = new(5, "شارژ ماهانه", "Monthly charge rule", 9, 2) }, WaterLine],
        new IssuedCharge(231, "Sample User", Preview.Totals, Preview.Lines, reversal));

    /// <summary>Everything the pages of charges read.</summary>
    public static FakeApi WithCharges(this FakeApi api, BlockReference? block = null) => api.WithTreasury(block)
        .Json($"GET {InBuilding}charges/cost-categories", new[] { Water, Repairs, Monthly })
        .Json($"GET {InBuilding}rules", new[] { MonthlyRule, BlockRule })
        .Json($"GET {InBuilding}apartments", new PagedList<ApartmentSummary>([.. Flats.Select(f => f with { Block = block })], 1, 200, 2))
        .Json($"GET {InBuilding}charges/batches", new PagedList<ChargeItem>([Issued with { Blocks = block is null ? [] : [block] }, Draft with { Id = 202 }], 1, 50, 2))
        .Json($"GET {InBuilding}charges/batches/201", DraftOf(MonthlyLine with { Block = block }, WaterLine))
        .Json($"GET {InBuilding}charges/batches/201/preview", Preview)
        .Json($"GET {InBuilding}charges/recurring", new[] { Recurring with { Lines = [MonthlyLine with { Block = block }] } })
        .Json($"GET {InBuilding}charges/recurring/401", Recurring)
        .Json($"GET {InBuilding}charges/recurring/401/preview", Preview);
}
