using BuildingHub.Domain.Charges;
using BuildingHub.Domain.Charges.Allocation;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Rules;

namespace BuildingHub.Domain.Tests.Charges;

/// <summary>Short ways to write apartments and charge lines. The owner's tenure of apartment n is n × 10, its first
/// resident's n × 10 + 1.</summary>
internal static class AllocationSamples
{
    /// <summary>Azar 1405: 30 days.</summary>
    public static readonly DateRange Azar = new(new DateOnly(2026, 11, 22), new DateOnly(2026, 12, 21));

    public static ApartmentFacts Lived(int id, decimal area = 80, int? residents = 2, decimal ratio = 1, long block = 1) =>
        With(id, block, Run(id, 1, 30, area, ratio, residents));

    /// <summary>No residency all month; the owner is known.</summary>
    public static ApartmentFacts Empty(int id, decimal area = 80, long block = 1) =>
        With(id, block, Run(id, 1, 30, area) with { IsVacant = true, Headcount = null, ResidencyId = null });

    public static ApartmentFacts With(int id, long block, params ApartmentDays[] days) =>
        new(id, block, id.ToString(System.Globalization.CultureInfo.InvariantCulture), Azar, days);

    public static ApartmentDays Run(int id, int firstDay, int lastDay, decimal area = 80, decimal ratio = 1, int? residents = 2) => new(
        new DateRange(Azar.Start.AddDays(firstDay - 1), Azar.Start.AddDays(lastDay - 1)), area, ratio, residents, false, id * 10, (id * 10) + 1);

    public static RuleSettings Settings(
        SplitMethod method,
        VacancyTreatment vacancy = VacancyTreatment.Full,
        decimal? percent = null,
        Proration proration = Proration.DayBased,
        long unit = 0,
        decimal buffer = 0) => new(method, vacancy, percent, proration, unit, buffer);

    public static AllocationLine Line(long rials, RuleSettings settings, PayerRole payer = PayerRole.Resident, long? block = null, params long[] exempt) =>
        new(payer, block, settings, Money.FromRials(rials), exempt.ToHashSet(), new Dictionary<long, Money>());

    public static AllocationLine Manual(RuleSettings settings, params (long Apartment, long Rials)[] amounts) =>
        new(PayerRole.Resident, null, settings, Money.Zero, new HashSet<long>(), amounts.ToDictionary(a => a.Apartment, a => Money.FromRials(a.Rials)));

    public static IEnumerable<(long Tenure, long Rials)> Owed(this LineAllocation allocation)
    {
        Assert.Empty(allocation.Problems);
        return allocation.Shares.Select(s => (s.TenureId, s.Share.Rials));
    }
}
