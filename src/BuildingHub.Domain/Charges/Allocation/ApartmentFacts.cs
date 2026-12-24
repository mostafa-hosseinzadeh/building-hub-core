using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;

namespace BuildingHub.Domain.Charges.Allocation;

/// <summary>A run of days on which everything a charge depends on stays the same for one apartment. A null value was not
/// recorded for those days; a null tenure means that none ran.</summary>
public sealed record ApartmentDays(
    DateRange Days,
    decimal? Area,
    decimal? Ratio,
    int? Headcount,
    bool IsVacant,
    long? OwnershipId,
    long? ResidencyId);

/// <summary>What the allocation needs to know about one apartment, for every day of <paramref name="Period"/>:
/// <paramref name="Days"/> covers the period in order, without a gap. Worked out once per batch and used by all of its
/// lines.</summary>
public sealed record ApartmentFacts(long ApartmentId, long BlockId, string Number, DateRange Period, IReadOnlyList<ApartmentDays> Days)
{
    /// <summary>Reads the facts of <paramref name="apartment"/> from its records. The other records must be the
    /// apartment's own.</summary>
    public static ApartmentFacts Create(
        DateRange period,
        Apartment apartment,
        IReadOnlyCollection<Tenure> tenures,
        IReadOnlyCollection<VacancyPeriod> vacancies,
        IReadOnlyCollection<Headcount> headcounts)
    {
        ArgumentNullException.ThrowIfNull(apartment);
        ArgumentNullException.ThrowIfNull(tenures);

        // The days on which a tenure or an attribute starts, and the days after one ends.
        var changes = tenures.SelectMany(t => Bounds(t.FromDate, t.ToDate))
            .Concat(apartment.AttributeValues.SelectMany(v => Bounds(v.EffectiveFrom, v.EffectiveTo)))
            .ToHashSet();
        var days = OccupancyCalculator.Segments(period, tenures, vacancies, headcounts)
            .SelectMany(segment => Cut(segment.Days, changes).Select(run => new ApartmentDays(
                run,
                apartment.ValueOn(ApartmentMeasure.Area, run.Start),
                apartment.ValueOn(ApartmentMeasure.Ratio, run.Start),
                segment.Headcount,
                segment.IsVacant,
                TenureOn(TenureKind.Ownership, run.Start),
                TenureOn(TenureKind.Residency, run.Start))));
        return new ApartmentFacts(apartment.Id, apartment.BlockId, apartment.Number, period, [.. days]);

        long? TenureOn(TenureKind kind, DateOnly day) => tenures.SingleOrDefault(t => t.Kind == kind && t.IsActiveOn(day))?.Id;
    }

    private static IEnumerable<DateOnly> Bounds(DateOnly from, DateOnly? to) => to is { } last ? [from, last.AddDays(1)] : [from];

    private static IEnumerable<DateRange> Cut(DateRange range, HashSet<DateOnly> changes)
    {
        var start = range.Start;
        foreach (var change in changes.Where(c => c > range.Start && c <= range.End).Order())
        {
            yield return new DateRange(start, change.AddDays(-1));
            start = change;
        }

        yield return new DateRange(start, range.End);
    }
}
