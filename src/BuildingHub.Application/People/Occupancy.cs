using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.People;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.People;

/// <summary>
/// Headcounts and vacancy periods per apartment, and the day-by-day occupancy that charges use (R-0002 FR-5, FR-6,
/// FR-8). Both kinds of period are corrected or deleted freely: an issued charge keeps the inputs it used (M3).
/// Reads are cut to the days of the apartment the user's <see cref="DataScope"/> shows (R-0004 FR-4, FR-5).
/// </summary>
public sealed class Occupancy(IAppDb db, AuditLog audit, DataScopes scopes)
{
    public const string HeadcountOverlapConstraint = "EX_Headcount_NoOverlap";
    public const string VacancyOverlapConstraint = "EX_VacancyPeriod_NoOverlap";

    public async Task<IReadOnlyList<HeadcountItem>> ListHeadcountsAsync(long apartmentId, CancellationToken cancellationToken)
    {
        var windows = (await scopes.GetAsync(cancellationToken)).WindowsFor(apartmentId);
        var headcounts = await db.Headcounts.AsNoTracking()
            .Where(h => h.ApartmentId == apartmentId)
            .OrderBy(h => h.FromDate)
            .ToListAsync(cancellationToken);
        return [.. headcounts.SelectMany(h => DateWindow.Clip(h.FromDate, h.ToDate, windows)
            .Select(w => new HeadcountItem(h.Id, h.ApartmentId, w.From, w.To, h.Count)))];
    }

    public async Task<IReadOnlyList<VacancyItem>> ListVacanciesAsync(long apartmentId, CancellationToken cancellationToken)
    {
        var windows = (await scopes.GetAsync(cancellationToken)).WindowsFor(apartmentId);
        var vacancies = await db.VacancyPeriods.AsNoTracking()
            .Where(v => v.ApartmentId == apartmentId)
            .OrderBy(v => v.FromDate)
            .ToListAsync(cancellationToken);
        return [.. vacancies.SelectMany(v => DateWindow.Clip(v.FromDate, v.ToDate, windows)
            .Select(w => new VacancyItem(v.Id, v.ApartmentId, w.From, w.To, v.Note)))];
    }

    public Task<Result<HeadcountItem>> CreateHeadcountAsync(CreateHeadcountRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return SafeAsync(
            HeadcountOverlapConstraint,
            PeopleErrors.HeadcountOverlap,
            async token =>
            {
                var created = Headcount.Create(request.ApartmentId, request.FromDate, request.ToDate, request.Count);
                if (!created.IsSuccess)
                {
                    return Result.Failure<HeadcountItem>(created.Errors);
                }

                var headcount = created.Value;
                if (!await ApartmentExistsAsync(request.ApartmentId, token))
                {
                    return new DomainError(PeopleErrors.UnknownReference, "apartmentId");
                }

                if (await HeadcountOverlapsAsync(headcount, token))
                {
                    return new DomainError(PeopleErrors.HeadcountOverlap);
                }

                db.Headcounts.Add(headcount);
                return await SaveAsync(headcount, "people.headcount_created", h => ToItem(h), ToItem, token);
            },
            cancellationToken);
    }

    public Task<Result<HeadcountItem>> UpdateHeadcountAsync(long id, UpdateHeadcountRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return SafeAsync(
            HeadcountOverlapConstraint,
            PeopleErrors.HeadcountOverlap,
            async token =>
            {
                var headcount = await db.Headcounts.SingleOrDefaultAsync(h => h.Id == id, token);
                if (headcount is null)
                {
                    return PeopleResults.NotFound;
                }

                var before = ToItem(headcount);
                var errors = headcount.Change(request.FromDate, request.ToDate, request.Count);
                if (errors.Count > 0)
                {
                    return Result.Failure<HeadcountItem>(errors);
                }

                if (await HeadcountOverlapsAsync(headcount, token))
                {
                    return new DomainError(PeopleErrors.HeadcountOverlap);
                }

                return await SaveAsync(headcount, "people.headcount_updated", h => new { Before = before, After = ToItem(h) }, ToItem, token);
            },
            cancellationToken);
    }

    public Task<Result<HeadcountItem>> DeleteHeadcountAsync(long id, CancellationToken cancellationToken) =>
        db.InTransactionAsync<HeadcountItem>(
            async token =>
            {
                var headcount = await db.Headcounts.SingleOrDefaultAsync(h => h.Id == id, token);
                if (headcount is null)
                {
                    return PeopleResults.NotFound;
                }

                db.Headcounts.Remove(headcount);
                return await SaveAsync(headcount, "people.headcount_deleted", h => ToItem(h), ToItem, token);
            },
            cancellationToken);

    public Task<Result<VacancyItem>> CreateVacancyAsync(CreateVacancyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return SafeAsync(
            VacancyOverlapConstraint,
            PeopleErrors.VacancyOverlap,
            async token =>
            {
                var created = VacancyPeriod.Create(request.ApartmentId, request.FromDate, request.ToDate, request.Note);
                if (!created.IsSuccess)
                {
                    return Result.Failure<VacancyItem>(created.Errors);
                }

                var vacancy = created.Value;
                if (!await ApartmentExistsAsync(request.ApartmentId, token))
                {
                    return new DomainError(PeopleErrors.UnknownReference, "apartmentId");
                }

                if (await VacancyOverlapsAsync(vacancy, token))
                {
                    return new DomainError(PeopleErrors.VacancyOverlap);
                }

                db.VacancyPeriods.Add(vacancy);
                return await SaveAsync(vacancy, "people.vacancy_created", v => ToItem(v), ToItem, token);
            },
            cancellationToken);
    }

    public Task<Result<VacancyItem>> UpdateVacancyAsync(long id, UpdateVacancyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return SafeAsync(
            VacancyOverlapConstraint,
            PeopleErrors.VacancyOverlap,
            async token =>
            {
                var vacancy = await db.VacancyPeriods.SingleOrDefaultAsync(v => v.Id == id, token);
                if (vacancy is null)
                {
                    return PeopleResults.NotFound;
                }

                var before = ToItem(vacancy);
                var errors = vacancy.Change(request.FromDate, request.ToDate, request.Note);
                if (errors.Count > 0)
                {
                    return Result.Failure<VacancyItem>(errors);
                }

                if (await VacancyOverlapsAsync(vacancy, token))
                {
                    return new DomainError(PeopleErrors.VacancyOverlap);
                }

                return await SaveAsync(vacancy, "people.vacancy_updated", v => new { Before = before, After = ToItem(v) }, ToItem, token);
            },
            cancellationToken);
    }

    public Task<Result<VacancyItem>> DeleteVacancyAsync(long id, CancellationToken cancellationToken) =>
        db.InTransactionAsync<VacancyItem>(
            async token =>
            {
                var vacancy = await db.VacancyPeriods.SingleOrDefaultAsync(v => v.Id == id, token);
                if (vacancy is null)
                {
                    return PeopleResults.NotFound;
                }

                db.VacancyPeriods.Remove(vacancy);
                return await SaveAsync(vacancy, "people.vacancy_deleted", v => ToItem(v), ToItem, token);
            },
            cancellationToken);

    /// <summary>The occupancy of an apartment from <paramref name="from"/> to <paramref name="to"/>, inclusive, in runs
    /// of equal vacancy and headcount.</summary>
    public async Task<Result<OccupancyResponse>> GetAsync(long apartmentId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (to < from)
        {
            return new DomainError(PeopleErrors.EndBeforeStart, "to");
        }

        var range = new DateRange(from, to);
        if (range.Days > OccupancyCalculator.MaxDays)
        {
            return new DomainError(PeopleErrors.OutOfRange, "to");
        }

        var windows = (await scopes.GetAsync(cancellationToken)).WindowsFor(apartmentId);
        if (!windows.Any(w => w.Overlaps(from, to)) || !await ApartmentExistsAsync(apartmentId, cancellationToken))
        {
            return PeopleResults.NotFound;
        }

        var residencies = await db.Tenures.AsNoTracking()
            .Where(t => t.ApartmentId == apartmentId && t.Kind == Domain.People.TenureKind.Residency
                && t.FromDate <= to && (t.ToDate == null || t.ToDate >= from))
            .ToListAsync(cancellationToken);
        var vacancies = await db.VacancyPeriods.AsNoTracking()
            .Where(v => v.ApartmentId == apartmentId && v.FromDate <= to && (v.ToDate == null || v.ToDate >= from))
            .ToListAsync(cancellationToken);
        var headcounts = await db.Headcounts.AsNoTracking()
            .Where(h => h.ApartmentId == apartmentId && h.FromDate <= to && (h.ToDate == null || h.ToDate >= from))
            .ToListAsync(cancellationToken);
        var segments = OccupancyCalculator.Segments(range, residencies, vacancies, headcounts);
        return new OccupancyResponse(
            apartmentId,
            [.. segments.SelectMany(s => DateWindow.Clip(s.Days.Start, s.Days.End, windows)
                .Select(w => new Contracts.People.OccupancySegment(w.From, w.To!.Value, s.IsVacant, s.Headcount)))]);
    }

    private static HeadcountItem ToItem(Headcount h) => new(h.Id, h.ApartmentId, h.FromDate, h.ToDate, h.Count);

    private static VacancyItem ToItem(VacancyPeriod v) => new(v.Id, v.ApartmentId, v.FromDate, v.ToDate, v.Note);

    private Task<bool> ApartmentExistsAsync(long apartmentId, CancellationToken cancellationToken) =>
        db.Apartments.AsNoTracking().AnyAsync(a => a.Id == apartmentId, cancellationToken);

    private Task<bool> HeadcountOverlapsAsync(Headcount headcount, CancellationToken cancellationToken) =>
        db.Headcounts.AsNoTracking().AnyAsync(
            h => h.Id != headcount.Id
                && h.ApartmentId == headcount.ApartmentId
                && (h.ToDate == null || h.ToDate >= headcount.FromDate)
                && (headcount.ToDate == null || h.FromDate <= headcount.ToDate),
            cancellationToken);

    private Task<bool> VacancyOverlapsAsync(VacancyPeriod vacancy, CancellationToken cancellationToken) =>
        db.VacancyPeriods.AsNoTracking().AnyAsync(
            v => v.Id != vacancy.Id
                && v.ApartmentId == vacancy.ApartmentId
                && (v.ToDate == null || v.ToDate >= vacancy.FromDate)
                && (vacancy.ToDate == null || v.FromDate <= vacancy.ToDate),
            cancellationToken);

    /// <summary>Saves the change, then records its audit event in the caller's transaction; <paramref name="changes"/>
    /// runs after the first save, so a new entity's id is known.</summary>
    private async Task<Result<TItem>> SaveAsync<TEntity, TItem>(
        TEntity entity,
        string action,
        Func<TEntity, object> changes,
        Func<TEntity, TItem> toItem,
        CancellationToken cancellationToken)
        where TEntity : TrackedEntity
    {
        await db.SaveAsync(cancellationToken);
        audit.Record(action, typeof(TEntity).Name, entity.Id, changes(entity));
        await db.SaveAsync(cancellationToken);
        return toItem(entity);
    }

    /// <summary>Runs a command in one transaction; a concurrent overlapping write still gives the domain error.</summary>
    private async Task<Result<T>> SafeAsync<T>(
        string constraint,
        string overlapCode,
        Func<CancellationToken, Task<Result<T>>> work,
        CancellationToken cancellationToken)
    {
        try
        {
            return await db.InTransactionAsync(work, cancellationToken);
        }
        catch (DbUpdateException e) when (db.IsOverlapViolation(e, constraint))
        {
            return new DomainError(overlapCode);
        }
    }
}
