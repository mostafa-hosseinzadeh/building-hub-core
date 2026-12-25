using BuildingHub.Domain.Charges;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.People;

namespace BuildingHub.Domain.Tests.Ledger;

/// <summary>The opening balance sheet, its entries and debts (R-0032).</summary>
public sealed class OpeningBalancesTests
{
    private const FundCode Resident = FundCode.ResidentOperating;
    private static readonly DateOnly Start = new(2026, 10, 7);
    private static readonly Dictionary<long, TenureKind> Kinds = new() { [1] = TenureKind.Residency, [2] = TenureKind.Ownership };

    [Fact]
    [Trait("AC", "R-0032.AC-1")]
    public void A_funds_balance_is_its_money_and_debts_less_credits_and_what_it_owes_the_manager()
    {
        var opening = Filled(Bank(50_000_000), CashBox(2_000_000), Debt(1, 8_000_000), Credit(1, 1_000_000), Owed(4_000_000));

        var sheet = Assert.Single(opening.Sheet());
        var draft = opening.Draft(Resident, Start, Kinds, "")!;

        Assert.Equal(55_000_000, sheet.Balance.Rials);
        Assert.Empty(draft.Validate());
        Assert.Equal((Start, JournalEntryKind.Opening), (draft.Date, draft.Kind));
        Assert.Equal(
            [
                ("1100", true, 50_000_000L, null, null), ("1110", true, 2_000_000L, null, null), ("1200", true, 8_000_000L, 1L, null),
                ("2100", false, 1_000_000L, 1L, null), ("2200", false, 4_000_000L, null, 9L), ("3900", false, 55_000_000L, null, null),
            ],
            draft.Lines.Select(l => (l.AccountCode, l.IsDebit, l.Amount.Rials, l.TenureId, l.ManagementTermId)));
    }

    [Fact]
    public void A_fund_that_owes_more_than_it_has_opens_below_zero_and_one_that_is_even_without_a_balance_line()
    {
        var opening = Filled(CashBox(100), Owed(300), Debt(2, 50, FundCode.Owner), Credit(2, 50, FundCode.Owner));

        var resident = opening.Draft(Resident, Start, Kinds, "")!;
        var owner = opening.Draft(FundCode.Owner, Start, Kinds, "")!;

        Assert.Equal(("3900", true, 200L), (resident.Lines[^1].AccountCode, resident.Lines[^1].IsDebit, resident.Lines[^1].Amount.Rials));
        Assert.Equal(["1210", "2110"], owner.Lines.Select(l => l.AccountCode));
        Assert.All([resident, owner], d => Assert.Empty(d.Validate()));
        Assert.Null(opening.Draft(FundCode.Reserve, Start, Kinds, ""));
    }

    [Fact]
    public void Figures_are_checked_by_place()
    {
        var errors = OpeningFigureInput.Check(
            [Bank(-1), Bank(0), Debt(1, 0), Debt(2, 10) with { OwedSince = Start.AddDays(1) }, Credit(1, JournalLine.MaxAmount.Rials + 1), Owed(5), Owed(5)], Start);

        Assert.Equal(
            [
                "money.bank: validation.out_of_range", "money: validation.duplicate", "debt1.amount: validation.must_be_positive",
                "debt2.owedSince: validation.out_of_range", "credit1.amount: validation.out_of_range", "owed: validation.duplicate",
            ],
            errors.Select(e => $"{e.Field}: {e.Code}"));
        Assert.Equal(
            [new DomainError("validation.out_of_range")],
            OpeningFigureInput.Check([Bank(JournalLine.MaxAmount.Rials), CashBox(1)], Start));
    }

    [Fact]
    public void Saving_again_replaces_the_figures_and_leaves_out_zeros()
    {
        var opening = Filled(Bank(10), Debt(1, 20));
        var debt = opening.Figures.Single(f => f.Kind == OpeningFigureKind.Debt);

        opening.Fill([Bank(0), Debt(1, 30), Debt(2, 5)]);

        Assert.Equal([(1L, 30L), (2L, 5L)], opening.Figures.Select(f => (f.TenureId!.Value, f.Amount.Rials)));
        Assert.Same(debt, opening.Figures.First());
    }

    [Fact]
    public void A_correction_changes_adds_and_cancels_opening_debts()
    {
        var opening = Filled(Debt(1, 100), Debt(2, 50) with { OwedSince = Start.AddDays(-9) });
        var debts = opening.Debts(Start);
        Assert.Equal([(100L, Start), (50L, Start.AddDays(-9))], debts.Select(d => (d.Amount.Rials, d.DueDate)));
        Assert.All(debts, d => Assert.Equal((ObligationKind.Opening, null), (d.Kind, d.ChargeLineId)));

        opening.Fill([Debt(1, 70), Debt(1, 5, FundCode.Reserve)]);
        var added = opening.CorrectDebts(debts, Start, out var paid);

        Assert.Empty(paid);
        Assert.Equal([(70L, false), (50L, true)], debts.Select(d => (d.Amount.Rials, d.IsCancelled)));
        Assert.Equal([(1L, FundCode.Reserve, 5L)], added.Select(d => (d.TenureId, d.Fund, d.Amount.Rials)));
    }

    private static OpeningBalances Filled(params OpeningFigureInput[] figures)
    {
        Assert.Empty(OpeningFigureInput.Check(figures, Start));
        var opening = OpeningBalances.Start();
        opening.Fill(figures);
        return opening;
    }

    private static OpeningFigureInput Bank(long rials) => new(new(OpeningFigureKind.Bank, Resident), rials, null, "money");

    private static OpeningFigureInput CashBox(long rials) => new(new(OpeningFigureKind.CashBox, Resident), rials, null, "money");

    private static OpeningFigureInput Debt(long tenure, long rials, FundCode fund = Resident) => new(new(OpeningFigureKind.Debt, fund, tenure), rials, null, "debt" + tenure);

    private static OpeningFigureInput Credit(long tenure, long rials, FundCode fund = Resident) => new(new(OpeningFigureKind.Credit, fund, tenure), rials, null, "credit" + tenure);

    private static OpeningFigureInput Owed(long rials) => new(new(OpeningFigureKind.OwedToManager, Resident, ManagementTermId: 9), rials, null, "owed");
}
