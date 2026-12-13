using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;
using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Common;
using Microsoft.EntityFrameworkCore;
using ApartmentMeasure = BuildingHub.Domain.Buildings.ApartmentMeasure;

namespace BuildingHub.Application.Buildings;

/// <summary>Apartments and their dated attributes (R-0001 FR-2, FR-3). The endpoints allow writes to the administrator only.</summary>
public sealed class Apartments(IAppDb db, AuditLog audit, TimeProvider clock)
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 200;

    /// <summary>The unique index on apartment numbers.</summary>
    public const string NumberIndex = "IX_Apartment_Number";

    public static readonly DomainError NotFound = new(Contracts.Errors.ErrorCodes.NotFound);

    /// <summary>Lists apartments with the attribute values valid on <paramref name="asOf"/> (today when null).
    /// <paramref name="sort"/> is <c>number</c>, <c>floor</c> or <c>changedAt</c> (default, newest first).</summary>
    public async Task<Result<PagedList<ApartmentSummary>>> ListAsync(
        DateOnly? asOf,
        bool? active,
        string? sort,
        string? dir,
        int? page,
        int? pageSize,
        CancellationToken cancellationToken)
    {
        var errors = new List<DomainError>();
        var pageNumber = page ?? 1;
        var size = pageSize ?? DefaultPageSize;
        if (pageNumber < 1)
        {
            errors.Add(new DomainError(BuildingErrors.OutOfRange, "page"));
        }

        if (size is < 1 or > MaxPageSize)
        {
            errors.Add(new DomainError(BuildingErrors.OutOfRange, "pageSize"));
        }

        var descending = dir?.ToUpperInvariant() switch
        {
            null => sort is null or "changedAt",
            "DESC" or "DSC" => true,
            "ASC" => false,
            _ => (bool?)null,
        };
        if (descending is null)
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "dir"));
        }

        if (sort is not (null or "number" or "floor" or "changedAt"))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "sort"));
        }

        if (errors.Count > 0)
        {
            return Result.Failure<PagedList<ApartmentSummary>>(errors);
        }

        var date = asOf ?? await TodayAsync(cancellationToken);
        var query = db.Apartments.AsNoTracking();
        if (active is not null)
        {
            query = query.Where(a => a.IsActive == active);
        }

        var total = await query.CountAsync(cancellationToken);
        var ordered = (sort, descending!.Value) switch
        {
            ("number", false) => query.OrderBy(a => a.Number.Length).ThenBy(a => a.Number),
            ("number", true) => query.OrderByDescending(a => a.Number.Length).ThenByDescending(a => a.Number),
            ("floor", false) => query.OrderBy(a => a.Floor).ThenBy(a => a.Number.Length).ThenBy(a => a.Number),
            ("floor", true) => query.OrderByDescending(a => a.Floor).ThenBy(a => a.Number.Length).ThenBy(a => a.Number),
            (_, false) => query.OrderBy(a => a.ModifiedAt ?? a.CreatedAt).ThenBy(a => a.Id),
            (_, true) => query.OrderByDescending(a => a.ModifiedAt ?? a.CreatedAt).ThenByDescending(a => a.Id),
        };
        var apartments = await ordered
            .Skip((pageNumber - 1) * size)
            .Take(size)
            .Include(a => a.AttributeValues.Where(v => v.EffectiveFrom <= date && (v.EffectiveTo == null || v.EffectiveTo >= date)))
            .ToListAsync(cancellationToken);

        return new PagedList<ApartmentSummary>([.. apartments.Select(a => Summarize(a, date))], pageNumber, size, total);
    }

    public async Task<Result<ApartmentDetails>> GetAsync(long id, DateOnly? asOf, CancellationToken cancellationToken)
    {
        var apartment = await db.Apartments.AsNoTracking()
            .Include(a => a.AttributeValues)
            .SingleOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (apartment is null)
        {
            return NotFound;
        }

        var date = asOf ?? await TodayAsync(cancellationToken);
        return Detail(apartment, date);
    }

    public async Task<Result<ApartmentDetails>> CreateAsync(CreateApartmentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var created = Apartment.Create(
            request.Number,
            request.Floor,
            request.Note,
            new ApartmentAttributes(request.Area, request.ParkingSpaces, request.StorageUnits),
            request.EffectiveFrom);
        if (!created.IsSuccess)
        {
            return Result.Failure<ApartmentDetails>(created.Errors);
        }

        return await InTransactionAsync(
            async token =>
            {
                var apartment = Apartment.Create(
                    request.Number,
                    request.Floor,
                    request.Note,
                    new ApartmentAttributes(request.Area, request.ParkingSpaces, request.StorageUnits),
                    request.EffectiveFrom).Value;
                if (await NumberTakenAsync(apartment.Number, null, token))
                {
                    return new DomainError(BuildingErrors.ApartmentNumberTaken);
                }

                db.Apartments.Add(apartment);
                return await SaveAsync(apartment, "building.apartment_created", new
                {
                    apartment.Number,
                    apartment.Floor,
                    request.Area,
                    request.ParkingSpaces,
                    request.StorageUnits,
                    request.EffectiveFrom,
                }, token);
            },
            cancellationToken);
    }

    public async Task<Result<ApartmentDetails>> UpdateAsync(long id, UpdateApartmentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await InTransactionAsync(
            async token =>
            {
                var apartment = await LoadAsync(id, token);
                if (apartment is null)
                {
                    return NotFound;
                }

                var before = new { apartment.Number, apartment.Floor, apartment.Note };
                var errors = apartment.ChangeDetails(request.Number, request.Floor, request.Note);
                if (errors.Count > 0)
                {
                    return Result.Failure<ApartmentDetails>(errors);
                }

                if (apartment.Number != before.Number && await NumberTakenAsync(apartment.Number, apartment.Id, token))
                {
                    return new DomainError(BuildingErrors.ApartmentNumberTaken);
                }

                return await SaveAsync(apartment, "building.apartment_updated", new
                {
                    Before = before,
                    After = new { apartment.Number, apartment.Floor, apartment.Note },
                }, token);
            },
            cancellationToken);
    }

    public async Task<Result<ApartmentDetails>> SetAttributesAsync(long id, SetApartmentAttributesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await InTransactionAsync(
            async token =>
            {
                var apartment = await LoadAsync(id, token);
                if (apartment is null)
                {
                    return NotFound;
                }

                var errors = apartment.SetAttributes(
                    new ApartmentAttributes(request.Area, request.ParkingSpaces, request.StorageUnits),
                    request.EffectiveFrom);
                if (errors.Count > 0)
                {
                    return Result.Failure<ApartmentDetails>(errors);
                }

                return await SaveAsync(apartment, "building.apartment_attributes_set", new
                {
                    request.Area,
                    request.ParkingSpaces,
                    request.StorageUnits,
                    request.EffectiveFrom,
                }, token);
            },
            cancellationToken);
    }

    /// <summary>Deactivates or reactivates an apartment. Repeating the same call changes nothing and records nothing.</summary>
    public Task<Result<ApartmentDetails>> SetActiveAsync(long id, bool active, CancellationToken cancellationToken) =>
        InTransactionAsync(
            async token =>
            {
                var apartment = await LoadAsync(id, token);
                if (apartment is null)
                {
                    return NotFound;
                }

                if (apartment.IsActive == active)
                {
                    return Detail(apartment, await TodayAsync(token));
                }

                if (active)
                {
                    apartment.Activate();
                }
                else
                {
                    apartment.Deactivate();
                }

                return await SaveAsync(apartment, active ? "building.apartment_activated" : "building.apartment_deactivated", null, token);
            },
            cancellationToken);

    private static ApartmentSummary Summarize(Apartment apartment, DateOnly date)
    {
        var area = apartment.ValueOn(ApartmentMeasure.Area, date);
        var parking = apartment.ValueOn(ApartmentMeasure.ParkingSpaces, date);
        var storage = apartment.ValueOn(ApartmentMeasure.StorageUnits, date);
        return new ApartmentSummary(
            apartment.Id,
            apartment.Number,
            apartment.Floor,
            apartment.Note,
            apartment.IsActive,
            area,
            parking is null ? null : (int)parking.Value,
            storage is null ? null : (int)storage.Value);
    }

    private static ApartmentDetails Detail(Apartment apartment, DateOnly date) => new(
        Summarize(apartment, date),
        [.. apartment.AttributeValues
            .OrderBy(v => v.Attribute)
            .ThenBy(v => v.EffectiveFrom)
            .Select(v => new ApartmentAttributeHistoryItem(ToContract(v.Attribute), v.Value, v.EffectiveFrom, v.EffectiveTo))]);

    private static Contracts.Building.ApartmentMeasure ToContract(ApartmentMeasure measure) => measure switch
    {
        ApartmentMeasure.Area => Contracts.Building.ApartmentMeasure.Area,
        ApartmentMeasure.ParkingSpaces => Contracts.Building.ApartmentMeasure.ParkingSpaces,
        ApartmentMeasure.StorageUnits => Contracts.Building.ApartmentMeasure.StorageUnits,
        _ => throw new ArgumentOutOfRangeException(nameof(measure), measure, null),
    };

    private Task<Apartment?> LoadAsync(long id, CancellationToken cancellationToken) =>
        db.Apartments.Include(a => a.AttributeValues).SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    private Task<bool> NumberTakenAsync(string number, long? exceptId, CancellationToken cancellationToken) =>
        db.Apartments.AsNoTracking().AnyAsync(a => a.Number == number && a.Id != exceptId, cancellationToken);

    private async Task<DateOnly> TodayAsync(CancellationToken cancellationToken)
    {
        var building = await db.Buildings.AsNoTracking().SingleAsync(cancellationToken);
        return building.DateOf(clock.GetUtcNow());
    }

    /// <summary>Saves the change and its audit event in the caller's transaction.</summary>
    private async Task<Result<ApartmentDetails>> SaveAsync(Apartment apartment, string action, object? changes, CancellationToken cancellationToken)
    {
        await db.SaveAsync(cancellationToken);
        audit.Record(action, nameof(Apartment), apartment.Id, changes);
        await db.SaveAsync(cancellationToken);
        return Detail(apartment, await TodayAsync(cancellationToken));
    }

    /// <summary>Runs a command in one transaction; a concurrent insert of the same number still gives the domain error.</summary>
    private async Task<Result<ApartmentDetails>> InTransactionAsync(
        Func<CancellationToken, Task<Result<ApartmentDetails>>> work,
        CancellationToken cancellationToken)
    {
        try
        {
            return await db.InTransactionAsync(work, cancellationToken);
        }
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, NumberIndex))
        {
            return new DomainError(BuildingErrors.ApartmentNumberTaken);
        }
    }
}
