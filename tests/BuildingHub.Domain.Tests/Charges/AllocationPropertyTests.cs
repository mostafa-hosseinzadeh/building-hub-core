using BuildingHub.Domain.Charges;
using BuildingHub.Domain.Charges.Allocation;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Rules;
using static BuildingHub.Domain.Tests.Charges.AllocationSamples;

namespace BuildingHub.Domain.Tests.Charges;

/// <summary>What must hold for every line (R-0008 NFR-1), over random buildings and settings. A failure names its seed,
/// which gives the same building again.</summary>
public sealed class AllocationPropertyTests
{
    private const int CasesPerMethod = 400;

    public static TheoryData<SplitMethod> Methods => [.. Enum.GetValues<SplitMethod>()];

    [Theory]
    [MemberData(nameof(Methods))]
    public void Shares_are_not_negative_and_add_up(SplitMethod method) => ForRandomCases(method, (line, apartments, result) =>
    {
        Assert.All(result.Shares, s => Assert.False(s.Share.IsNegative));
        var perApartment = result.Shares.GroupBy(s => s.ApartmentId).ToDictionary(g => g.Key, g => Money.Sum(g.Select(s => s.Share)));
        switch (method)
        {
            case SplitMethod.Fixed:
                Assert.All(perApartment.Values, amount => Assert.True(amount <= line.Amount));
                break;
            case SplitMethod.ManualList:
                Assert.All(perApartment, a => Assert.Equal(line.ManualAmounts[a.Key], a.Value));
                break;
            default:
                Assert.Equal(line.Amount, result.Total);
                break;
        }

        // Every apartment of the line either has a share or a reason for having none.
        var ofLine = apartments.Where(a => line.BlockId is null || a.BlockId == line.BlockId).Select(a => a.ApartmentId).Order();
        Assert.Equal(ofLine, perApartment.Keys.Concat(result.WithoutShare.Select(w => w.ApartmentId)).Order());
    });

    [Theory]
    [InlineData(SplitMethod.Equal)]
    [InlineData(SplitMethod.Area)]
    [InlineData(SplitMethod.Residents)]
    [InlineData(SplitMethod.Ratio)]
    public void A_share_is_within_one_rial_of_its_exact_part(SplitMethod method) => ForRandomCases(method, (line, _, result) =>
        Assert.All(result.Shares, s =>
        {
            var exact = line.Amount.Rials * (s.Weight / result.TotalWeight);
            Assert.InRange(s.Share.Rials, exact - 1.001m, exact + 1.001m);
        }));

    [Theory]
    [MemberData(nameof(Methods))]
    public void Rounding_and_buffer_stay_in_their_bounds(SplitMethod method) => ForRandomCases(method, (line, _, result) =>
        Assert.All(result.Shares, s =>
        {
            var unit = line.Settings.RoundingUnit;
            Assert.InRange(s.Rounding.Rials, 0, Math.Max(0, unit - 1));
            Assert.True(unit == 0 || s.Charged.Rials % unit == 0);
            Assert.InRange(s.Buffer.Rials - (s.Charged.Rials * line.Settings.BufferPercent / 100), -0.5m, 0.5m);
        }));

    [Theory]
    [MemberData(nameof(Methods))]
    public void The_order_of_the_apartments_changes_nothing(SplitMethod method) => ForRandomCases(method, (line, apartments, result) =>
    {
        var again = AllocationEngine.Allocate(line, [.. apartments.Reverse()]);

        Assert.Equal(
            result.Shares.Select(s => (s.TenureId, s.Weight, s.Share, s.Rounding, s.Buffer)),
            again.Shares.Select(s => (s.TenureId, s.Weight, s.Share, s.Rounding, s.Buffer)));
    });

    [Theory]
    [MemberData(nameof(Methods))]
    public void Exempt_apartments_and_other_blocks_have_no_share(SplitMethod method) => ForRandomCases(method, (line, apartments, result) =>
    {
        var blocks = apartments.ToDictionary(a => a.ApartmentId, a => a.BlockId);
        Assert.All(result.Shares, s =>
        {
            Assert.DoesNotContain(s.ApartmentId, line.ExemptApartmentIds);
            Assert.True(line.BlockId is null || blocks[s.ApartmentId] == line.BlockId);
        });
    });

    private static void ForRandomCases(SplitMethod method, Action<AllocationLine, ApartmentFacts[], LineAllocation> check)
    {
        var split = 0;
        for (var seed = 1; seed <= CasesPerMethod; seed++)
        {
            var random = new Random(seed);
            var apartments = Enumerable.Range(1, random.Next(1, 41)).Select(id => RandomApartment(random, id)).ToArray();
            var line = RandomLine(random, method, apartments);
            var result = AllocationEngine.Allocate(line, apartments);
            if (!result.IsSuccess)
            {
                // Every apartment has an owner and its values, so only a line without a payer is left.
                Assert.Equal(ChargeErrors.NobodyPays, Assert.Single(result.Problems).Code);
                continue;
            }

            split++;
            try
            {
                check(line, apartments, result);
            }
            catch (Exception e)
            {
                throw new InvalidOperationException($"Failed for {method} with seed {seed}.", e);
            }
        }

        Assert.True(split > CasesPerMethod * 3 / 4, $"Only {split} cases were split.");
    }

    private static ApartmentFacts RandomApartment(Random random, int id)
    {
        var days = new List<ApartmentDays>();
        for (var first = 1; first <= 30;)
        {
            var last = random.Next(3) == 0 ? random.Next(first, 31) : 30;
            var run = Run(id, first, last, random.Next(1, 30_000) / 100m, random.Next(1, 1_000) / 100m, random.Next(0, 9));
            days.Add(random.Next(5) switch
            {
                0 => run with { ResidencyId = null, Headcount = null, IsVacant = true },
                1 => run with { IsVacant = true },
                2 => run with { ResidencyId = (id * 1_000) + first },
                _ => run,
            });
            first = last + 1;
        }

        return With(id, random.Next(1, 3), [.. days]);
    }

    private static AllocationLine RandomLine(Random random, SplitMethod method, ApartmentFacts[] apartments)
    {
        var vacancy = (VacancyTreatment)random.Next(3);
        var settings = Settings(
            method,
            vacancy,
            vacancy == VacancyTreatment.Percentage ? random.Next(1, 10_000) / 100m : null,
            (Proration)random.Next(2),
            RuleSettings.RoundingUnits[random.Next(RuleSettings.RoundingUnits.Count)],
            random.Next(0, 1_001) / 100m);
        var block = random.Next(4) == 0 ? random.Next(1, 3) : (long?)null;
        var exempt = apartments.Where(_ => random.Next(8) == 0).Select(a => a.ApartmentId).ToHashSet();
        var manual = apartments.Where(a => (block is null || a.BlockId == block) && random.Next(4) > 0)
            .ToDictionary(a => a.ApartmentId, _ => Money.FromRials(random.NextInt64(0, 50_000_000)));

        // Up to 100 billion rials, and often only a few, where the remainders matter most.
        var amount = Money.FromRials(random.Next(3) == 0 ? random.Next(1, 100) : random.NextInt64(1, 100_000_000_000));
        return new AllocationLine((PayerRole)random.Next(2), block, settings, amount, exempt, manual);
    }
}
