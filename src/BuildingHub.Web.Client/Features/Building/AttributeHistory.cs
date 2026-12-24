using BuildingHub.Contracts.Building;

namespace BuildingHub.Web.Client.Features.Building;

/// <summary>One period in which area, ratio, parking and storage all stayed the same.</summary>
public sealed record AttributeRow(DateOnly From, DateOnly? To, decimal? Area, decimal? Ratio, decimal? ParkingSpaces, decimal? StorageUnits);

/// <summary>
/// Joins the separate histories of the dated attributes into one table: a row starts wherever any of them
/// changes (R-0001 FR-3, AC-4).
/// </summary>
public static class AttributeHistory
{
    public static IReadOnlyList<AttributeRow> Rows(IReadOnlyList<ApartmentAttributeHistoryItem> history)
    {
        ArgumentNullException.ThrowIfNull(history);
        var starts = history.Select(h => h.EffectiveFrom).Distinct().Order().ToList();
        var rows = new List<AttributeRow>(starts.Count);
        for (var i = 0; i < starts.Count; i++)
        {
            var from = starts[i];
            DateOnly? to = i + 1 < starts.Count ? starts[i + 1].AddDays(-1) : LastEnd(history, from);
            rows.Add(new(from, to, ValueOn(history, ApartmentMeasure.Area, from), ValueOn(history, ApartmentMeasure.Ratio, from), ValueOn(history, ApartmentMeasure.ParkingSpaces, from), ValueOn(history, ApartmentMeasure.StorageUnits, from)));
        }

        return rows;
    }

    private static decimal? ValueOn(IReadOnlyList<ApartmentAttributeHistoryItem> history, ApartmentMeasure measure, DateOnly date) =>
        history.FirstOrDefault(h => h.Measure == measure && h.EffectiveFrom <= date && (h.EffectiveTo is null || h.EffectiveTo >= date))?.Value;

    // The last row ends when every value valid on its first day ends; normally they run on without an end.
    private static DateOnly? LastEnd(IReadOnlyList<ApartmentAttributeHistoryItem> history, DateOnly from)
    {
        var current = history.Where(h => h.EffectiveFrom <= from && (h.EffectiveTo is null || h.EffectiveTo >= from)).ToList();
        return current.Count > 0 && current.All(h => h.EffectiveTo is not null) ? current.Max(h => h.EffectiveTo) : null;
    }
}
