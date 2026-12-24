using BuildingHub.Domain.Charges;
using BuildingHub.Domain.Charges.Allocation;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.Rules;
using static BuildingHub.Domain.Tests.Charges.AllocationSamples;

namespace BuildingHub.Domain.Tests.Charges;

/// <summary>Charges, their lines and debts, without the database (R-0008 FR-1 to FR-11).</summary>
public sealed class ChargeBatchTests
{
    private static readonly DateOnly Today = Azar.End;

    [Fact]
    public void Issuing_makes_a_debt_per_tenure_and_one_entry_that_balances_in_each_fund()
    {
        // Apartment 2 is empty, so its owner owes the resident cost, in the fund of the cost (FR-13).
        var (batch, lines) = Batch((1_000_001, Settings(SplitMethod.Equal, unit: 1_000, buffer: 5), null), (3_000_000, Settings(SplitMethod.Equal), 7));

        var debts = batch.Issue(Today, Today.AddDays(10), Today, lines).Value;
        var entry = batch.Draft(lines);

        // 500,001 and 500,000 are rounded up to 501,000 and 500,000, and the buffer is 5% of that.
        Assert.Equal(
            [
                (11, ObligationKind.Charge, FundCode.ResidentOperating, 501_000), (11, ObligationKind.Buffer, FundCode.ShortfallCoverage, 25_050),
                (20, ObligationKind.Charge, FundCode.ResidentOperating, 500_000), (20, ObligationKind.Buffer, FundCode.ShortfallCoverage, 25_000),
                (11, ObligationKind.Charge, FundCode.ResidentOperating, 1_500_000), (20, ObligationKind.Charge, FundCode.ResidentOperating, 1_500_000),
            ],
            debts.Select(d => (d.TenureId, d.Kind, d.Fund, d.AmountRials)));
        Assert.All(debts, d => Assert.Equal((Today.AddDays(10), 0, false), (d.DueDate, d.PaidRials, d.IsCancelled)));
        Assert.Equal((ChargeBatchState.Issued, 4_051_050), (batch.State, batch.Total!.Value.Rials));
        Assert.Equal((Today, JournalEntryKind.Charge), (entry.Date, entry.Kind));
        Assert.Equal(
            [
                ("1200", FundCode.ResidentOperating, 11, null, 501_000, 0), ("1200", FundCode.ShortfallCoverage, 11, null, 25_050, 0),
                ("1210", FundCode.ResidentOperating, 20, null, 500_000, 0), ("1210", FundCode.ShortfallCoverage, 20, null, 25_000, 0),
                ("1200", FundCode.ResidentOperating, 11, 7, 1_500_000, 0), ("1210", FundCode.ResidentOperating, 20, 7, 1_500_000, 0),
                ("4100", FundCode.ResidentOperating, null, null, 0, 1_000_001), ("4900", FundCode.ResidentOperating, null, null, 0, 999), ("4500", FundCode.ShortfallCoverage, null, null, 0, 50_050),
                ("4100", FundCode.ResidentOperating, null, 7L, 0, 3_000_000),
            ],
            entry.Lines.Select(l => (l.AccountCode, l.Fund, l.TenureId, l.BlockId, l.IsDebit ? l.Amount.Rials : 0, l.IsDebit ? 0 : l.Amount.Rials)));
        Assert.All(entry.Lines.GroupBy(l => l.Fund), f => Assert.Equal(f.Where(l => l.IsDebit).Sum(l => l.Amount.Rials), f.Where(l => !l.IsDebit).Sum(l => l.Amount.Rials)));
    }

    [Fact]
    public void An_issued_charge_is_not_changed_only_reversed_with_its_debts()
    {
        var (batch, lines) = Batch((1_000_000, Settings(SplitMethod.Equal), null));
        Assert.Throws<InvalidOperationException>(() => batch.Reverse([]));
        var debts = batch.Issue(Today, Today, Today, lines).Value;

        Assert.Equal([ChargeErrors.BatchIssued], batch.Change("Other", Azar.Start, Azar.End, []).Select(e => e.Code));
        Assert.Equal([ChargeErrors.BatchIssued], batch.Issue(Today, Today, Today, lines).Errors.Select(e => e.Code));

        batch.Reverse(debts);

        Assert.Equal(ChargeBatchState.Reversed, batch.State);
        Assert.All(debts, d => Assert.True(d.IsCancelled));
    }

    [Fact]
    public void The_dates_of_an_issue_are_checked()
    {
        var (batch, lines) = Batch((1_000_000, Settings(SplitMethod.Equal), null));

        var errors = batch.Issue(Today.AddDays(1), Today, Today, lines).Errors;

        Assert.Equal(["issueDate: validation.out_of_range", "dueDate: validation.end_before_start"], errors.Select(e => $"{e.Field}: {e.Code}"));
        Assert.Equal(ChargeBatchState.Draft, batch.State);
    }

    [Theory]
    [InlineData(1, 0, 1, "to: validation.end_before_start")]
    [InlineData(0, 366, 1, "to: validation.out_of_range")]
    [InlineData(0, 365, 1, null)]
    [InlineData(0, 0, 0, "name: validation.required")]
    public void A_period_is_a_year_at_most(int from, int to, int nameLength, string? error)
    {
        var errors = ChargeBatch.Create(new string('a', nameLength), Azar.Start.AddDays(from), Azar.Start.AddDays(to), []).Errors;

        Assert.Equal(error is null ? [] : [error], errors.Select(e => $"{e.Field}: {e.Code}"));
    }

    [Fact]
    public void A_recurring_charge_names_its_charge_after_the_month_and_copies_its_lines()
    {
        var recurring = RecurringCharge.Create("Monthly charge", [Line(1_000_000, Settings(SplitMethod.Fixed), null)]).Value;

        var month = ChargeBatch.From(recurring, null, new DateOnly(2026, 11, 22), new DateOnly(2026, 12, 21)).Value;

        Assert.Equal("Monthly charge 1405/09", month.Name);
        Assert.Equal(Money.FromRials(1_000_000), Assert.Single(month.Lines).Amount);
        Assert.NotSame(recurring.Lines.Single(), month.Lines.Single());
        Assert.Equal("Monthly charge", ChargeBatch.From(recurring, " ", Azar.Start, Azar.End.AddDays(-1)).Value.Name);
        Assert.Equal("Autumn", ChargeBatch.From(recurring, "Autumn", Azar.Start, Azar.End).Value.Name);
        Assert.Equal("to", Assert.Single(ChargeBatch.From(recurring, null, Azar.End, Azar.Start).Errors).Field);
        Assert.Equal(["lines"], RecurringCharge.Create("Monthly charge", []).Errors.Select(e => e.Field));
    }

    [Fact]
    public void A_line_follows_a_rule_or_has_settings_and_has_the_amounts_its_method_needs()
    {
        var equal = Settings(SplitMethod.Equal);
        var list = Settings(SplitMethod.ManualList);
        var amounts = new[] { new ApartmentAmount(1, 100) };

        Check(Input(100, settings: equal));
        Check(Input(100, rule: 1));
        Check(Input(null, rule: 1, amounts: amounts));
        Check(Input(100), "settings: validation.required");
        Check(Input(100, rule: 1, settings: equal), "settings: validation.not_applicable");
        Check(Input(null, settings: equal), "amount: validation.required");
        Check(Input(0, settings: equal), "amount: validation.must_be_positive");
        Check(Input(100, settings: equal, amounts: amounts), "apartmentAmounts: validation.not_applicable");
        Check(Input(100, settings: equal, exempt: [1, 1]), "exemptApartmentIds: validation.duplicate");
        Check(Input(null, settings: list), "apartmentAmounts: validation.required");
        Check(Input(100, settings: list, amounts: amounts, exempt: [1]), "amount: validation.not_applicable", "exemptApartmentIds: validation.not_applicable");
        Check(Input(null, settings: list, amounts: [new(1, 5), new(1, 0)]), "apartmentAmounts[1].amount: validation.must_be_positive", "apartmentAmounts: validation.duplicate");
        Check(Input(100, settings: equal with { BufferPercent = 11 }), "settings.bufferPercent: validation.out_of_range");
        Assert.Equal(["expenseId"], ChargeLine.Create(Input(100, settings: equal) with { ExpenseId = 1 }, 0, recurring: true).Errors.Select(e => e.Field));

        static void Check(ChargeLineInput input, params string[] errors) =>
            Assert.Equal(errors, ChargeLine.Create(input, 0, recurring: false).Errors.Select(e => $"{e.Field}: {e.Code}"));

        static ChargeLineInput Input(long? amount, RuleSettings? settings = null, long? rule = null, long[]? exempt = null, ApartmentAmount[]? amounts = null) =>
            new(1, null, amount, rule, settings, null, null, exempt ?? [], amounts ?? []);
    }

    private static ChargeLine Line(long rials, RuleSettings settings, long? block) =>
        ChargeLine.Create(new ChargeLineInput(1, block, rials, null, settings, null, null, [], []), 0, recurring: false).Value;

    /// <summary>A charge of apartment 1, where a resident lives, and the empty apartment 2.</summary>
    private static (ChargeBatch Batch, IReadOnlyList<AllocatedLine> Lines) Batch(params (long Rials, RuleSettings Settings, long? Block)[] wanted)
    {
        var category = CostCategory.Create(new CostCategoryInput("شارژ", "Charge", PayerRole.Resident, FundCode.ResidentOperating, 1, null, VacancyTreatment.Full, null)).Value;
        List<ChargeLine> lines = [.. wanted.Select(w => Line(w.Rials, w.Settings, w.Block))];
        var batch = ChargeBatch.Create("Azar", Azar.Start, Azar.End, lines).Value;
        return (batch, lines.ConvertAll(l => new AllocatedLine(l, category, "4100", null, AllocationEngine.Allocate(
            AllocationSamples.Line(l.Amount!.Value.Rials, l.Settings!), [Lived(1), Empty(2)]))));
    }
}
