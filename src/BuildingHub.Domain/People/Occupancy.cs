using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.People;

/// <summary>
/// The number of people living in an apartment for a period (R-0002 FR-5). Zero is allowed: resident-based shares
/// for that period are then zero (AC-5). Periods of one apartment never overlap (FR-8).
/// </summary>
public sealed class Headcount : TrackedEntity, ITenantOwned
{
    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public const int MaxCount = 100;

    private Headcount()
    {
    }

    public long ApartmentId { get; private set; }

    public DateOnly FromDate { get; private set; }

    public DateOnly? ToDate { get; private set; }

    public int Count { get; private set; }

    public static Result<Headcount> Create(long apartmentId, DateOnly fromDate, DateOnly? toDate, int count)
    {
        var headcount = new Headcount { ApartmentId = apartmentId };
        var errors = headcount.Change(fromDate, toDate, count);
        return errors.Count > 0 ? Result.Failure<Headcount>(errors) : headcount;
    }

    public IReadOnlyList<DomainError> Change(DateOnly fromDate, DateOnly? toDate, int count)
    {
        var errors = new List<DomainError>();
        DatedPeriod.Validate(fromDate, toDate, "toDate", errors);
        if (count is < 0 or > MaxCount)
        {
            errors.Add(new DomainError(PeopleErrors.OutOfRange, "count"));
        }

        if (errors.Count == 0)
        {
            (FromDate, ToDate, Count) = (fromDate, toDate, count);
        }

        return errors;
    }
}

/// <summary>A period the manager marks an apartment as vacant (R-0002 FR-6), for example while a residency exists
/// but nobody lives there. Days without an active residency are vacant without one.</summary>
public sealed class VacancyPeriod : TrackedEntity, ITenantOwned
{
    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public const int NoteMaxLength = 500;

    private VacancyPeriod()
    {
    }

    public long ApartmentId { get; private set; }

    public DateOnly FromDate { get; private set; }

    public DateOnly? ToDate { get; private set; }

    public string? Note { get; private set; }

    public static Result<VacancyPeriod> Create(long apartmentId, DateOnly fromDate, DateOnly? toDate, string? note)
    {
        var vacancy = new VacancyPeriod { ApartmentId = apartmentId };
        var errors = vacancy.Change(fromDate, toDate, note);
        return errors.Count > 0 ? Result.Failure<VacancyPeriod>(errors) : vacancy;
    }

    public IReadOnlyList<DomainError> Change(DateOnly fromDate, DateOnly? toDate, string? note)
    {
        var errors = new List<DomainError>();
        DatedPeriod.Validate(fromDate, toDate, "toDate", errors);
        var trimmed = TextRules.OptionalText(note, NoteMaxLength, "note", errors);
        if (errors.Count == 0)
        {
            (FromDate, ToDate, Note) = (fromDate, toDate, trimmed);
        }

        return errors;
    }
}

/// <summary>A run of days with the same occupancy. <see cref="Headcount"/> is null where none was recorded.</summary>
public sealed record OccupancySegment(DateRange Days, bool IsVacant, int? Headcount);

/// <summary>Works out, day by day, whether an apartment is vacant and how many people live there (R-0002 FR-5, FR-6).
/// Charge calculations (M3) use it; the vacancy rule decides what a vacant apartment pays.</summary>
public static class OccupancyCalculator
{
    /// <summary>The longest range one call covers, about ten years.</summary>
    public const int MaxDays = 3700;

    /// <summary>
    /// Splits <paramref name="range"/> into runs of equal occupancy. A day is vacant when no residency is active or an
    /// explicit vacancy period covers it. The inputs must belong to one apartment and not overlap within their kind.
    /// </summary>
    public static IReadOnlyList<OccupancySegment> Segments(
        DateRange range,
        IEnumerable<Tenure> residencies,
        IEnumerable<VacancyPeriod> vacancies,
        IEnumerable<Headcount> headcounts)
    {
        if (range.Days > MaxDays)
        {
            throw new ArgumentOutOfRangeException(nameof(range), range, $"At most {MaxDays} days.");
        }

        var lived = residencies.Where(t => t.Kind == TenureKind.Residency).ToList();
        var empty = vacancies.ToList();
        var counts = headcounts.ToList();
        var segments = new List<OccupancySegment>();
        DateOnly? start = null;
        (bool Vacant, int? Count) current = default;
        for (var day = range.Start; day <= range.End; day = day.AddDays(1))
        {
            var vacant = !lived.Any(t => t.IsActiveOn(day)) || empty.Any(v => DatedPeriod.Contains(v.FromDate, v.ToDate, day));
            var count = counts.SingleOrDefault(h => DatedPeriod.Contains(h.FromDate, h.ToDate, day))?.Count;
            if (start is null)
            {
                (start, current) = (day, (vacant, count));
            }
            else if ((vacant, count) != current)
            {
                segments.Add(new OccupancySegment(new DateRange(start.Value, day.AddDays(-1)), current.Vacant, current.Count));
                (start, current) = (day, (vacant, count));
            }
        }

        segments.Add(new OccupancySegment(new DateRange(start!.Value, range.End), current.Vacant, current.Count));
        return segments;
    }
}
