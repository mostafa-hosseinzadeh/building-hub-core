using BuildingHub.Application.Common;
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
    /// opened with every year between it and the ones there are, so years follow each other without a hole: forward
    /// once the year before it has started, so a mistyped date opens nothing far ahead; and backward to the year of
    /// the go-live date, which the manager may move before the building is live. Any other date has no fiscal year.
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
        var (first, last) = (years[0], years[^1]);
        FiscalYear? year = null;
        while (date > last.EndDate && last.StartDate <= today)
        {
            last = year = Open(last.EndDate.AddDays(1));
        }

        while (date < first.StartDate && building.GoLiveDate < first.StartDate && first.Status == FiscalYearStatus.Open)
        {
            first = year = Open(first.StartDate.AddDays(-1));
        }

        if (year is null || date < year.StartDate || date > year.EndDate)
        {
            return new DomainError(LedgerErrors.NoFiscalYear);
        }

        await db.SaveAsync(cancellationToken);
        return year;

        FiscalYear Open(DateOnly day)
        {
            var next = FiscalYear.OpenFor(day, building.FiscalYearStartMonth, building.FiscalYearStartDay);
            db.FiscalYears.Add(next);
            return next;
        }
    }

    private Task<FiscalYear?> FindAsync(DateOnly date, CancellationToken cancellationToken) =>
        db.FiscalYears.AsNoTracking().SingleOrDefaultAsync(y => y.StartDate <= date && date <= y.EndDate, cancellationToken);
}
