using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using static BuildingHub.Domain.Ledger.JournalLineDraft;

namespace BuildingHub.Domain.Tests.Ledger;

/// <summary>What an entry must satisfy before it is posted (R-0007 FR-3, AC-1).</summary>
public sealed class JournalEntryDraftTests
{
    [Fact]
    [Trait("AC", "R-0007.AC-1")]
    public void A_debit_in_one_fund_and_a_credit_in_another_do_not_balance()
    {
        var errors = Draft(Debit("5200", FundCode.ResidentOperating, Rials(100)), Credit("1100", FundCode.Owner, Rials(100))).Validate();

        Assert.Equal([new DomainError("ledger.fund_unbalanced")], errors);
    }

    [Fact]
    public void An_entry_may_touch_several_funds_when_each_balances()
    {
        var errors = Draft(
            Debit("1200", FundCode.ResidentOperating, Rials(100)),
            Credit("4100", FundCode.ResidentOperating, Rials(60)),
            Credit("4210", FundCode.ResidentOperating, Rials(40)),
            Debit("1200", FundCode.ShortfallCoverage, Rials(5)),
            Credit("4500", FundCode.ShortfallCoverage, Rials(5))).Validate();

        Assert.Empty(errors);
    }

    [Fact]
    public void Every_amount_is_positive_and_within_the_largest()
    {
        var most = JournalLine.MaxAmount;
        Assert.Empty(Draft(Debit("5200", FundCode.Owner, most), Credit("1100", FundCode.Owner, most)).Validate());

        var errors = Draft(
            Debit("5200", FundCode.Owner, Money.Zero),
            Debit("5200", FundCode.Owner, Rials(-1)),
            Credit("1100", FundCode.Owner, most + Rials(1)),
            Credit("1100", FundCode.Owner, Rials(long.MinValue))).Validate();

        Assert.Equal(["lines[0].amount", "lines[1].amount", "lines[2].amount", "lines[3].amount"], errors.Select(e => e.Field));
        Assert.All(errors, e => Assert.Equal("validation.out_of_range", e.Code));
    }

    [Fact]
    public void An_entry_needs_a_description_and_lines()
    {
        var errors = new JournalEntryDraft(new DateOnly(2026, 3, 21), JournalEntryKind.Adjusting, " ", []).Validate();

        Assert.Equal(["description", "lines"], errors.Select(e => e.Field));
    }

    [Fact]
    public void Only_a_reversal_names_the_entry_it_reverses()
    {
        var draft = Draft(Debit("5200", FundCode.Owner, Rials(1)), Credit("1100", FundCode.Owner, Rials(1)));

        Assert.Throws<InvalidOperationException>(() => (draft with { ReversesEntryId = 1 }).Validate());
        Assert.Throws<InvalidOperationException>(() => (draft with { Kind = JournalEntryKind.Reversal }).Validate());
        Assert.Empty((draft with { Kind = JournalEntryKind.Reversal, ReversesEntryId = 1 }).Validate());
    }

    private static JournalEntryDraft Draft(params JournalLineDraft[] lines) =>
        new(new DateOnly(2026, 3, 21), JournalEntryKind.Adjusting, "Sample entry", lines);

    private static Money Rials(long rials) => Money.FromRials(rials);
}
