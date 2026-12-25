using BuildingHub.Application.Common;
using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Ledger;

/// <summary>Finds the fiscal year of a date and opens years as they are needed (R-0007 FR-5): "the next year starts by
/// itself".</summary>
public sealed class FiscalYears(IAppDb db, ILedgerLocks locks, TimeProvider clock)
{
    /// <summary>
    /// The fiscal year that contains <paramref name="date"/>. Runs in the caller's transaction. A missing year is
    /// opened with every year between it and the last one there is, so years follow each other without a hole, once the
    /// year before it has started, so a mistyped date opens nothing far ahead. Any other date has no fiscal year, such
    /// as one before the start day of the books (R-0032 FR-6). When the building's start day changed, the first year
    /// opened after that is the gap-filler period.
    /// </summary>
    public async Task<Result<FiscalYear>> ForDateAsync(DateOnly date, CancellationToken cancellationToken)
    {
        if (await FindAsync(date, cancellationToken) is { } existing)
        {
            return existing;
        }

        await locks.LockFiscalYearsAsync(cancellationToken);
        var years = await db.FiscalYears.AsNoTracking().OrderBy(y => y.StartDate).ToListAsync(cancellationToken);
        if (years.Find(y => y.StartDate <= date && date <= y.EndDate) is { } opened)
        {
            return opened;
        }

        var building = await db.Buildings.AsNoTracking().SingleAsync(cancellationToken);
        var today = building.DateOf(clock.GetUtcNow());
        var last = years[^1];
        FiscalYear? year = null;
        while (date > last.EndDate && last.StartDate <= today)
        {
            last = year = FiscalYear.OpenAfter(last.EndDate, building.FiscalYearStartMonth, building.FiscalYearStartDay);
            db.FiscalYears.Add(year);
        }

        if (year is null || date > year.EndDate)
        {
            return new DomainError(LedgerErrors.NoFiscalYear);
        }

        await db.SaveAsync(cancellationToken);
        return year;
    }

    /// <summary>Brings the initial period in line with the start day and the fiscal-year start of
    /// <paramref name="building"/> while its books have not started. Call it under the building's lock; the caller
    /// saves.</summary>
    internal async Task MoveFirstAsync(Building building, CancellationToken cancellationToken)
    {
        if (!building.IsLive)
        {
            (await db.FiscalYears.SingleAsync(cancellationToken)).StartOn(building.GoLiveDate, building.FiscalYearStartMonth, building.FiscalYearStartDay);
        }
    }

    /// <summary>The periods that follow the last opened year without being opened: up to the one of
    /// <paramref name="today"/>, and, when a change of the start day is planned, the gap-filler period and the first
    /// year with the new start.</summary>
    internal static IReadOnlyList<DateRange> NotOpened(DateOnly lastEnd, Building building, DateOnly today)
    {
        var periods = new List<DateRange>();
        while (lastEnd < today)
        {
            Add();
        }

        if (HasPlannedStart(lastEnd, building))
        {
            Add();
            Add();
        }

        return periods;

        void Add()
        {
            var next = FiscalYear.PeriodAfter(lastEnd, building.FiscalYearStartMonth, building.FiscalYearStartDay);
            periods.Add(next);
            lastEnd = next.End;
        }
    }

    /// <summary>True when the period after <paramref name="lastEnd"/> is a gap-filler period.</summary>
    internal static bool HasPlannedStart(DateOnly lastEnd, Building building) =>
        FiscalYear.StartOf(lastEnd.AddDays(1)) != (building.FiscalYearStartMonth, building.FiscalYearStartDay);

    private Task<FiscalYear?> FindAsync(DateOnly date, CancellationToken cancellationToken) =>
        db.FiscalYears.AsNoTracking().SingleOrDefaultAsync(y => y.StartDate <= date && date <= y.EndDate, cancellationToken);
}
