using BuildingHub.Domain.Charges;
using BuildingHub.Domain.Charges.Allocation;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Rules;
using static BuildingHub.Domain.Tests.Charges.AllocationSamples;

namespace BuildingHub.Domain.Tests.Charges;

/// <summary>Worked examples of the allocation (R-0008). The database side of the criteria follows in step 3.5.</summary>
public sealed class AllocationEngineTests
{
    [Fact]
    [Trait("AC", "R-0008.AC-1")]
    public void The_rial_left_over_goes_to_the_first_apartment()
    {
        var result = AllocationEngine.Allocate(Line(1_000_000, Settings(SplitMethod.Equal)), [Lived(3), Lived(1), Lived(2)]);

        Assert.Equal([(11, 333_334), (21, 333_333), (31, 333_333)], result.Owed());
        Assert.Equal(1_000_000, result.Total.Rials);
    }

    [Fact]
    [Trait("AC", "R-0008.AC-2")]
    public void Area_splits_in_proportion()
    {
        var result = AllocationEngine.Allocate(Line(9_000_000, Settings(SplitMethod.Area)), [Lived(1, 60), Lived(2, 90), Lived(3, 150)]);

        Assert.Equal([(11, 1_800_000), (21, 2_700_000), (31, 4_500_000)], result.Owed());
        Assert.Equal(150m * 30, result.Shares[2].Weight);
        Assert.Equal(300m * 30, result.TotalWeight);
        Assert.Equal([new ShareBasis(Azar, 150, false)], result.Shares[2].Basis);
    }

    [Fact]
    [Trait("AC", "R-0008.AC-3")]
    public void A_vacant_apartment_has_no_share_of_water_and_the_others_pay_it()
    {
        var result = AllocationEngine.Allocate(
            Line(6_000_000, Settings(SplitMethod.Residents, VacancyTreatment.None)), [Lived(1, residents: 1), Lived(2, residents: 2), Empty(3)]);

        Assert.Equal([(11, 2_000_000), (21, 4_000_000)], result.Owed());
        Assert.Equal([new ApartmentWithoutShare(3, NoShareReason.Vacant)], result.WithoutShare);
    }

    [Fact]
    [Trait("AC", "R-0008.AC-4")]
    public void The_buffer_is_beside_the_share()
    {
        var share = Assert.Single(AllocationEngine.Allocate(Line(1_000_000, Settings(SplitMethod.Equal, buffer: 5)), [Lived(1)]).Shares);

        Assert.Equal((1_000_000, 50_000), (share.Charged.Rials, share.Buffer.Rials));
    }

    [Theory]
    [Trait("AC", "R-0008.AC-5")]
    [InlineData(SplitMethod.Equal)]
    [InlineData(SplitMethod.Area)]
    [InlineData(SplitMethod.Residents)]
    [InlineData(SplitMethod.Ratio)]
    [InlineData(SplitMethod.Fixed)]
    [InlineData(SplitMethod.ManualList)]
    public void A_change_of_residents_on_day_11_splits_the_share_10_to_20(SplitMethod method)
    {
        var apartment = With(4, 1, Run(4, 1, 10), Run(4, 11, 30) with { ResidencyId = 42 });
        var line = method == SplitMethod.ManualList ? Manual(Settings(method), (4, 3_000_000)) : Line(3_000_000, Settings(method));

        Assert.Equal([(41, 1_000_000), (42, 2_000_000)], AllocationEngine.Allocate(line, [apartment]).Owed());
    }

    [Fact]
    public void Period_end_charges_the_state_of_the_last_day()
    {
        var changed = With(1, 1, Run(1, 1, 29, residents: 9), Run(1, 30, 30, residents: 1) with { ResidencyId = 12 });
        var emptied = With(2, 1, Run(2, 1, 20), Run(2, 21, 30) with { ResidencyId = null, Headcount = null, IsVacant = true });

        var result = AllocationEngine.Allocate(
            Line(4_000_000, Settings(SplitMethod.Residents, VacancyTreatment.None, proration: Proration.PeriodEnd)), [changed, emptied, Lived(3, residents: 3)]);

        Assert.Equal([(12, 1_000_000), (31, 3_000_000)], result.Owed());
        Assert.Equal(Azar.End, Assert.Single(result.Shares[0].Basis).Days.Start);
    }

    [Fact]
    [Trait("AC", "R-0008.AC-7")]
    public void The_owner_of_an_empty_apartment_owes_half_the_base_charge_and_no_water()
    {
        ApartmentFacts[] apartments = [Lived(1), Lived(2), Empty(3)];

        var charge = AllocationEngine.Allocate(Line(1_000_000, Settings(SplitMethod.Fixed, VacancyTreatment.Percentage, 50)), apartments);
        var water = AllocationEngine.Allocate(Line(900_000, Settings(SplitMethod.Residents, VacancyTreatment.None)), apartments);

        // What a vacant apartment does not pay of a fixed amount is not charged to the others.
        Assert.Equal([(11, 1_000_000), (21, 1_000_000), (30, 500_000)], charge.Owed());
        Assert.Equal(TenureKind.Ownership, charge.Shares[2].TenureKind);
        Assert.DoesNotContain(water.Shares, s => s.ApartmentId == 3);
    }

    [Fact]
    [Trait("AC", "R-0008.AC-8")]
    public void The_resident_of_an_apartment_marked_vacant_owes_the_charge()
    {
        var away = With(5, 1, Run(5, 1, 30) with { IsVacant = true });

        Assert.Equal([(51, 1_000_000)], AllocationEngine.Allocate(Line(1_000_000, Settings(SplitMethod.Fixed)), [away]).Owed());
    }

    [Fact]
    [Trait("AC", "R-0028.AC-3")]
    public void A_line_of_one_block_is_split_among_its_apartments()
    {
        ApartmentFacts[] apartments = [Lived(1, block: 1), Lived(2, block: 1), Lived(3, block: 2), Lived(4, block: 2), Lived(5, block: 2)];

        var result = AllocationEngine.Allocate(Line(10_000_000, Settings(SplitMethod.Equal), PayerRole.Owner, block: 1), apartments);

        Assert.Equal([(10, 5_000_000), (20, 5_000_000)], result.Owed());
        Assert.Empty(result.WithoutShare);
    }

    [Fact]
    public void A_vacant_apartment_weighs_less_and_the_others_share_the_rest()
    {
        var result = AllocationEngine.Allocate(Line(2_500_000, Settings(SplitMethod.Equal, VacancyTreatment.Percentage, 50)), [Lived(1), Lived(2), Empty(3)]);

        Assert.Equal([(11, 1_000_000), (21, 1_000_000), (30, 500_000)], result.Owed());
    }

    [Fact]
    public void An_exempt_apartment_pays_nothing_and_needs_no_payer()
    {
        var nobody = With(2, 1, Run(2, 1, 30) with { OwnershipId = null, ResidencyId = null, IsVacant = true });

        var result = AllocationEngine.Allocate(Line(1_000_000, Settings(SplitMethod.Equal), exempt: 2), [Lived(1), nobody]);

        Assert.Equal([(11, 1_000_000)], result.Owed());
        Assert.Equal([new ApartmentWithoutShare(2, NoShareReason.Exempt)], result.WithoutShare);
    }

    [Fact]
    public void A_custom_ratio_splits_in_proportion() =>
        Assert.Equal(
            [(11, 1_000_000), (21, 2_500_000)],
            AllocationEngine.Allocate(Line(3_500_000, Settings(SplitMethod.Ratio)), [Lived(1), Lived(2, ratio: 2.5m)]).Owed());

    [Fact]
    public void A_manual_amount_is_charged_as_entered_also_when_vacant()
    {
        var result = AllocationEngine.Allocate(
            Manual(Settings(SplitMethod.ManualList, VacancyTreatment.None), (1, 700_000), (3, 200_000)), [Lived(1), Lived(2), Empty(3)]);

        Assert.Equal([(11, 700_000), (30, 200_000)], result.Owed());
        Assert.Equal([new ApartmentWithoutShare(2, NoShareReason.NotListed)], result.WithoutShare);
    }

    [Fact]
    public void A_manual_amount_for_an_apartment_that_is_not_charged_is_a_problem()
    {
        var line = Manual(Settings(SplitMethod.ManualList), (1, 700_000), (2, 200_000)) with { BlockId = 1 };

        var result = AllocationEngine.Allocate(line, [Lived(1), Lived(2, block: 2)]);

        Assert.Equal([new AllocationProblem("validation.unknown_reference", 2)], result.Problems);
    }

    /// <summary>The water bill of the accepted prototype (prototypes/m3/charge.html).</summary>
    [Fact]
    public void Shares_are_rounded_up_and_the_buffer_follows_the_rounded_share()
    {
        ApartmentFacts[] apartments =
        [
            Lived(1, residents: 3),
            Lived(2, residents: 2),
            Empty(3),
            With(4, 1, Run(4, 1, 10, residents: 2), Run(4, 11, 30, residents: 4) with { ResidencyId = 42 }),
            With(5, 1, Run(5, 1, 30) with { IsVacant = true }),
            Lived(6, residents: 5),
        ];

        var result = AllocationEngine.Allocate(Line(7_400_000, Settings(SplitMethod.Residents, VacancyTreatment.None, unit: 10_000, buffer: 5)), apartments);

        Assert.Equal([(11, 1_665_000), (21, 1_110_000), (41, 370_000), (42, 1_480_000), (61, 2_775_000)], result.Owed());
        Assert.Equal([5_000, 0, 0, 0, 5_000], result.Shares.Select(s => s.Rounding.Rials));
        Assert.Equal([83_500, 55_500, 18_500, 74_000, 139_000], result.Shares.Select(s => s.Buffer.Rials));
        Assert.Equal((7_400_000, 10_000, 370_500), (result.Total.Rials, result.TotalRounding.Rials, result.TotalBuffer.Rials));
        Assert.Equal(400m, result.TotalWeight);
    }

    /// <summary>The gas bill of the accepted prototype, with a change of residents in apartment 4.</summary>
    [Fact]
    public void The_largest_remainder_gets_the_last_rial()
    {
        ApartmentFacts[] apartments =
        [
            Lived(1, 80), Lived(2, 95), Empty(3, 100), With(4, 1, Run(4, 1, 10), Run(4, 11, 30) with { ResidencyId = 42 }), Lived(6, 140),
        ];

        var result = AllocationEngine.Allocate(Line(18_500_000, Settings(SplitMethod.Area, VacancyTreatment.None)), apartments);

        Assert.Equal([(11, 3_746_836), (21, 4_449_367), (41, 1_248_945), (42, 2_497_890), (61, 6_556_962)], result.Owed());
    }

    [Fact]
    [Trait("FR", "R-0008.FR-13")]
    public void Days_without_a_payer_are_named_with_their_apartment()
    {
        var gap = With(2, 1,
            Run(2, 1, 3) with { OwnershipId = null, ResidencyId = null, IsVacant = true },
            Run(2, 4, 5, area: 90) with { OwnershipId = null, ResidencyId = null, IsVacant = true },
            Run(2, 6, 30));

        var result = AllocationEngine.Allocate(Line(1_000_000, Settings(SplitMethod.Equal)), [Lived(1), gap]);

        Assert.Empty(result.Shares);
        Assert.Equal([new AllocationProblem("charges.no_payer", 2, new DateRange(Azar.Start, Azar.Start.AddDays(4)))], result.Problems);

        // Days that cost nothing need nobody to pay them.
        Assert.True(AllocationEngine.Allocate(Line(1_000_000, Settings(SplitMethod.Equal, VacancyTreatment.None)), [Lived(1), gap]).IsSuccess);
    }

    [Fact]
    public void An_owner_cost_is_not_passed_to_the_resident()
    {
        var unowned = With(1, 1, Run(1, 1, 30) with { OwnershipId = null });

        var result = AllocationEngine.Allocate(Line(1_000_000, Settings(SplitMethod.Equal), PayerRole.Owner), [unowned]);

        Assert.Equal("charges.no_payer", Assert.Single(result.Problems).Code);
    }

    [Fact]
    public void An_unrecorded_headcount_of_a_lived_in_apartment_is_a_problem_and_zero_is_not()
    {
        var line = Line(1_000_000, Settings(SplitMethod.Residents));

        var unrecorded = AllocationEngine.Allocate(line, [Lived(1), Lived(2, residents: null)]);
        var zero = AllocationEngine.Allocate(line, [Lived(1), Lived(2, residents: 0), Empty(3)]);

        Assert.Equal([new AllocationProblem("charges.value_missing", 2, Azar)], unrecorded.Problems);
        Assert.Equal([(11, 1_000_000)], zero.Owed());
        Assert.Equal([new ApartmentWithoutShare(2, NoShareReason.NoResidents), new ApartmentWithoutShare(3, NoShareReason.Vacant)], zero.WithoutShare);
    }

    [Fact]
    public void A_line_nobody_pays_is_a_problem() =>
        Assert.Equal(
            [new AllocationProblem("charges.nobody_pays")],
            AllocationEngine.Allocate(Line(1_000_000, Settings(SplitMethod.Equal), exempt: 1), [Lived(1)]).Problems);

    [Fact]
    public void Numbers_break_ties_in_their_natural_order()
    {
        var result = AllocationEngine.Allocate(Line(4, Settings(SplitMethod.Equal)), [Lived(10), Lived(9), Lived(2)]);

        Assert.Equal([(21, 2), (91, 1), (101, 1)], result.Owed());
    }

    [Fact]
    public void Wrong_input_is_a_programming_error()
    {
        var other = Lived(2) with { Period = new DateRange(Azar.Start, Azar.Start) };

        Assert.Throws<ArgumentException>(() => AllocationEngine.Allocate(Line(0, Settings(SplitMethod.Equal)), [Lived(1)]));
        Assert.Throws<ArgumentException>(() => AllocationEngine.Allocate(Line(1, Settings(SplitMethod.Equal, buffer: 11)), [Lived(1)]));
        Assert.Throws<ArgumentException>(() => AllocationEngine.Allocate(Line(1, Settings(SplitMethod.Equal)), [Lived(1), other]));
        Assert.Throws<ArgumentException>(() => AllocationEngine.Allocate(Line(1, Settings(SplitMethod.Equal)), [Lived(1), Lived(1)]));
        Assert.Throws<ArgumentException>(() => AllocationEngine.Allocate(Manual(Settings(SplitMethod.ManualList), (1, -1)), [Lived(1)]));
    }
}
