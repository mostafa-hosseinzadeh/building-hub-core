using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;
using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;
using ApartmentMeasure = BuildingHub.Domain.Buildings.ApartmentMeasure;

namespace BuildingHub.Application.Buildings;

/// <summary>Apartments and their dated attributes (R-0001 FR-2, FR-3). The endpoints allow writes to the administrator only.</summary>
public sealed class Apartments(IAppDb db, AuditLog audit, Ledger.ILedgerLocks locks, Billing.BillingStatus billing, ITenantContext tenant, TimeProvider clock)
{
    /// <summary>The unique index on apartment numbers.</summary>
    public const string NumberIndex = "IX_Apartment_Number";

    public static readonly DomainError NotFound = new(Contracts.Errors.ErrorCodes.NotFound);

    /// <summary>Lists apartments with the attribute values valid on <paramref name="asOf"/> (today when null).
    /// <paramref name="sort"/> is <c>number</c> (block by block, R-0028 FR-4), <c>floor</c> or <c>changedAt</c> (default, newest first).</summary>
    public async Task<Result<PagedList<ApartmentSummary>>> ListAsync(
        DateOnly? asOf,
        bool? active,
        long? blockId,
        string? sort,
        string? dir,
        int? page,
        int? pageSize,
        CancellationToken cancellationToken)
    {
        var parsed = ListQuery.Parse(sort, dir, page, pageSize, "number", "floor");
        if (!parsed.IsSuccess)
        {
            return Result.Failure<PagedList<ApartmentSummary>>(parsed.Errors);
        }

        var list = parsed.Value;
        var date = asOf ?? await TodayAsync(cancellationToken);
        var query = db.Apartments.AsNoTracking();
        if (active is not null)
        {
            query = query.Where(a => a.IsActive == active);
        }

        if (blockId is not null)
        {
            query = query.Where(a => a.BlockId == blockId);
        }

        var total = await query.CountAsync(cancellationToken);
        var ordered = (list.Sort, list.Descending) switch
        {
            ("number", false) => ByBlock(query).ThenBy(a => a.Number.Length).ThenBy(a => a.Number),
            ("number", true) => ByBlock(query).ThenByDescending(a => a.Number.Length).ThenByDescending(a => a.Number),
            ("floor", false) => query.OrderBy(a => a.Floor).ThenBy(a => a.Number.Length).ThenBy(a => a.Number),
            ("floor", true) => query.OrderByDescending(a => a.Floor).ThenBy(a => a.Number.Length).ThenBy(a => a.Number),
            (_, false) => query.OrderBy(a => a.ModifiedAt ?? a.CreatedAt).ThenBy(a => a.Id),
            (_, true) => query.OrderByDescending(a => a.ModifiedAt ?? a.CreatedAt).ThenByDescending(a => a.Id),
        };
        var apartments = await ordered
            .Skip(list.Skip)
            .Take(list.PageSize)
            .Include(a => a.AttributeValues.Where(v => v.EffectiveFrom <= date && (v.EffectiveTo == null || v.EffectiveTo >= date)))
            .ToListAsync(cancellationToken);

        var blocks = await ShownBlocks.ByIdAsync(db, cancellationToken);
        return new PagedList<ApartmentSummary>([.. apartments.Select(a => Summarize(a, date, blocks))], list.Page, list.PageSize, total);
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

        return await DetailAsync(apartment, asOf, cancellationToken);
    }

    public async Task<Result<ApartmentDetails>> CreateAsync(CreateApartmentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await InTransactionAsync(
            async token =>
            {
                var block = await BlockForAsync(request.BlockId, token);
                var created = Apartment.Create(
                    block.IsSuccess ? block.Value : 0,
                    request.Number,
                    request.Floor,
                    request.Note,
                    new ApartmentAttributes(request.Area, request.ParkingSpaces, request.StorageUnits, request.Ratio),
                    request.EffectiveFrom);
                if (!block.IsSuccess || !created.IsSuccess)
                {
                    return Result.Failure<ApartmentDetails>([.. block.Errors, .. created.Errors]);
                }

                var apartment = created.Value;
                if (await NumberTakenAsync(apartment, token))
                {
                    return new DomainError(BuildingErrors.ApartmentNumberTaken);
                }

                db.Apartments.Add(apartment);
                return await SaveAsync(apartment, "building.apartment_created", new
                {
                    apartment.Number,
                    apartment.BlockId,
                    apartment.Floor,
                    request.Area,
                    request.ParkingSpaces,
                    request.StorageUnits,
                    request.Ratio,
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

                if (apartment.Number != before.Number && await NumberTakenAsync(apartment, token))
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

    /// <summary>Moves an apartment to another block, under a number that is free there, until a charge for its block alone was
    /// issued to it (R-0028 FR-5).</summary>
    public async Task<Result<ApartmentDetails>> MoveAsync(long id, MoveApartmentRequest request, CancellationToken cancellationToken)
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

                if (request.BlockId != apartment.BlockId)
                {
                    await locks.LockFiscalYearsAsync(token);
                    if (await FixedBlocks.CheckAsync(db, [id], token) is { } isFixed)
                    {
                        return isFixed;
                    }
                }

                var before = new { apartment.BlockId, apartment.Number };
                var block = await BlockForAsync(request.BlockId, token);
                IReadOnlyList<DomainError> errors = [.. block.Errors, .. apartment.MoveTo(request.BlockId, request.Number)];
                if (errors.Count > 0)
                {
                    return Result.Failure<ApartmentDetails>(errors);
                }

                if (await NumberTakenAsync(apartment, token))
                {
                    return new DomainError(BuildingErrors.ApartmentNumberTaken);
                }

                return await SaveAsync(
                    apartment, "building.apartment_moved", new { Before = before, After = new { apartment.BlockId, apartment.Number } }, token);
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
                    new ApartmentAttributes(request.Area, request.ParkingSpaces, request.StorageUnits, request.Ratio),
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
                    request.Ratio,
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
                    return await DetailAsync(apartment, null, token);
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

    private static ApartmentSummary Summarize(Apartment apartment, DateOnly date, ShownBlocks blocks)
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
            storage is null ? null : (int)storage.Value,
            apartment.ValueOn(ApartmentMeasure.Ratio, date),
            blocks.Find(apartment.BlockId));
    }

    private async Task<ApartmentDetails> DetailAsync(Apartment apartment, DateOnly? asOf, CancellationToken cancellationToken) => new(
        Summarize(apartment, asOf ?? await TodayAsync(cancellationToken), await ShownBlocks.ByIdAsync(db, cancellationToken)),
        [.. apartment.AttributeValues
            .OrderBy(v => v.Attribute)
            .ThenBy(v => v.EffectiveFrom)
            .Select(v => new ApartmentAttributeHistoryItem(ToContract(v.Attribute), v.Value, v.EffectiveFrom, v.EffectiveTo))]);

    private static Contracts.Building.ApartmentMeasure ToContract(ApartmentMeasure measure) => measure switch
    {
        ApartmentMeasure.Area => Contracts.Building.ApartmentMeasure.Area,
        ApartmentMeasure.ParkingSpaces => Contracts.Building.ApartmentMeasure.ParkingSpaces,
        ApartmentMeasure.StorageUnits => Contracts.Building.ApartmentMeasure.StorageUnits,
        ApartmentMeasure.Ratio => Contracts.Building.ApartmentMeasure.Ratio,
        _ => throw new ArgumentOutOfRangeException(nameof(measure), measure, null),
    };

    private Task<Apartment?> LoadAsync(long id, CancellationToken cancellationToken) =>
        db.Apartments.Include(a => a.AttributeValues).SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    private Task<bool> NumberTakenAsync(Apartment apartment, CancellationToken cancellationToken) =>
        db.Apartments.AsNoTracking().AnyAsync(
            a => a.BlockId == apartment.BlockId && a.Number == apartment.Number && a.Id != apartment.Id, cancellationToken);

    /// <summary>The block asked for, or the building's only one when none is named (R-0028 FR-1, AC-1).</summary>
    private async Task<Result<long>> BlockForAsync(long? id, CancellationToken cancellationToken)
    {
        var blocks = await db.Blocks.AsNoTracking().Select(b => b.Id).ToListAsync(cancellationToken);
        return id is { } asked
            ? blocks.Contains(asked) ? asked : new DomainError(PeopleErrors.UnknownReference, "blockId")
            : blocks.Count == 1 ? blocks[0] : new DomainError(PeopleErrors.Required, "blockId");
    }

    private IOrderedQueryable<Apartment> ByBlock(IQueryable<Apartment> apartments) => apartments
        .OrderBy(a => db.Blocks.Where(b => b.Id == a.BlockId).Select(b => b.SortOrder).First())
        .ThenBy(a => a.BlockId);

    private async Task<DateOnly> TodayAsync(CancellationToken cancellationToken)
    {
        var building = await db.Buildings.AsNoTracking().SingleAsync(cancellationToken);
        return building.DateOf(clock.GetUtcNow());
    }

    /// <summary>Saves the change and its audit event in the caller's transaction.</summary>
    private async Task<Result<ApartmentDetails>> SaveAsync(Apartment apartment, string action, object? changes, CancellationToken cancellationToken)
    {
        await db.SaveAsync(cancellationToken);

        // A building below the free limit starts its trial when it reaches it (R-0026 FR-1b).
        if (await billing.StartTrialIfDueAsync(tenant.TenantId!.Value, cancellationToken))
        {
            audit.Record("billing.trial_started", nameof(Domain.Billing.Subscription), null);
        }

        audit.Record(action, nameof(Apartment), apartment.Id, changes);
        await db.SaveAsync(cancellationToken);
        return await DetailAsync(apartment, null, cancellationToken);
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
        catch (DbUpdateException e) when (db.IsReferenceViolation(e))
        {
            // The block was removed at the same moment.
            return new DomainError(PeopleErrors.UnknownReference, "blockId");
        }
    }
}
