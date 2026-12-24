using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Charges;
using BuildingHub.Domain.Charges.Allocation;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Rules;
using static BuildingHub.Domain.Tests.Charges.AllocationSamples;

namespace BuildingHub.Domain.Tests.Charges;

public sealed class ApartmentFactsTests
{
    private static readonly DateOnly Before = Azar.Start.AddYears(-1);

    [Fact]
    public void A_run_ends_wherever_a_tenure_a_value_a_vacancy_or_a_headcount_changes()
    {
        var apartment = Apartment.Create(7, "5", null, null, new ApartmentAttributes(80, 0, 0, 1.5m), Before).Value;
        Assert.Empty(apartment.SetAttributes(new ApartmentAttributes(95, 0, 0, 1.5m), Day(16)));
        var owner = Identified(1, Tenure.CreateOwnership(0, Before, null, [new CoOwnerShare(1, 100)]));
        var first = Identified(2, Tenure.CreateResidency(0, Before, Day(10), null));
        var second = Identified(3, Tenure.CreateResidency(0, Day(11), null, null));
        var away = VacancyPeriod.Create(0, Day(21), Day(25), null).Value;
        var two = Headcount.Create(0, Before, Day(27), 2).Value;
        var four = Headcount.Create(0, Day(28), null, 4).Value;

        var facts = ApartmentFacts.Create(Azar, apartment, [second, owner, first], [away], [four, two]);

        Assert.Equal((7, "5", Azar), (facts.BlockId, facts.Number, facts.Period));
        Assert.Equal(
            [
                new(new(Day(1), Day(10)), 80, 1.5m, 2, false, 1, 2),
                new(new(Day(11), Day(15)), 80, 1.5m, 2, false, 1, 3),
                new(new(Day(16), Day(20)), 95, 1.5m, 2, false, 1, 3),
                new(new(Day(21), Day(25)), 95, 1.5m, 2, true, 1, 3),
                new(new(Day(26), Day(27)), 95, 1.5m, 2, false, 1, 3),
                new(new(Day(28), Day(30)), 95, 1.5m, 4, false, 1, 3),
            ],
            facts.Days);
    }

    [Fact]
    public void Days_before_the_first_records_have_no_values_and_no_tenure()
    {
        var apartment = Apartment.Create(1, "5", null, null, new ApartmentAttributes(80, 0, 0, 1), Day(6)).Value;
        var owner = Identified(1, Tenure.CreateOwnership(0, Day(6), null, [new CoOwnerShare(1, 100)]));

        var facts = ApartmentFacts.Create(Azar, apartment, [owner], [], []);

        Assert.Equal(
            [new(new(Day(1), Day(5)), null, null, null, true, null, null), new(new(Day(6), Day(30)), 80, 1, null, true, 1, null)],
            facts.Days);
    }

    [Fact]
    [Trait("AC", "R-0001.AC-4")]
    public void A_charge_by_area_uses_the_area_valid_in_its_period()
    {
        var apartment = Apartment.Create(1, "5", null, null, new ApartmentAttributes(80, 0, 0, 1), Before).Value;
        var owner = Identified(1, Tenure.CreateOwnership(0, Before, null, [new CoOwnerShare(1, 100)]));
        Assert.Empty(apartment.SetAttributes(new ApartmentAttributes(95, 0, 0, 1), Azar.Start));

        Assert.Equal(95, AreaCharged(Azar));
        Assert.Equal(80, AreaCharged(new DateRange(Azar.Start.AddDays(-30), Azar.Start.AddDays(-1))));

        decimal AreaCharged(DateRange period)
        {
            var result = AllocationEngine.Allocate(
                Line(1_000_000, Settings(SplitMethod.Area), PayerRole.Owner), [ApartmentFacts.Create(period, apartment, [owner], [], [])]);
            return Assert.Single(Assert.Single(result.Shares).Basis).Value;
        }
    }

    private static DateOnly Day(int day) => Azar.Start.AddDays(day - 1);

    /// <summary>The database gives a tenure its id; here the test does.</summary>
    private static Tenure Identified(long id, Result<Tenure> tenure)
    {
        typeof(TrackedEntity).GetProperty(nameof(TrackedEntity.Id))!.SetValue(tenure.Value, id);
        return tenure.Value;
    }
}
