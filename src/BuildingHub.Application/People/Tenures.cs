using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Buildings;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.People;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;
using CoOwnerShare = BuildingHub.Domain.People.CoOwnerShare;
using TenureKind = BuildingHub.Domain.People.TenureKind;

namespace BuildingHub.Application.People;

/// <summary>
/// Ownership and residency tenures (R-0002 FR-2 to FR-4, FR-8). Overlaps are checked here for a clear error and
/// guaranteed by the database exclusion constraint, which also catches two requests racing each other.
/// Dates and people can be corrected: an issued charge keeps what it was worked out from (R-0008 FR-8), its debts stay
/// with the tenure, and a tenure is never deleted.
/// </summary>
public sealed class Tenures(IAppDb db, AuditLog audit, DataScopes scopes)
{
    /// <summary>The database constraint that keeps tenures of one kind from overlapping for an apartment.</summary>
    public const string OverlapConstraint = "EX_Tenure_NoOverlap";

    /// <summary>Lists tenures, filtered by apartment, person (co-owner or contact), kind and the date they are active
    /// on. <paramref name="sort"/> is <c>fromDate</c> or <c>changedAt</c> (default, newest first).</summary>
    public async Task<Result<PagedList<TenureSummary>>> ListAsync(
        long? apartmentId,
        long? partyId,
        Contracts.People.TenureKind? kind,
        DateOnly? activeOn,
        string? sort,
        string? dir,
        int? page,
        int? pageSize,
        CancellationToken cancellationToken)
    {
        var parsed = ListQuery.Parse(sort, dir, page, pageSize, "fromDate");
        if (!parsed.IsSuccess)
        {
            return Result.Failure<PagedList<TenureSummary>>(parsed.Errors);
        }

        var list = parsed.Value;
        var query = db.Tenures.AsNoTracking().Where((await scopes.GetAsync(cancellationToken)).TenureFilter());
        if (apartmentId is not null)
        {
            query = query.Where(t => t.ApartmentId == apartmentId);
        }

        if (partyId is not null)
        {
            query = query.Where(t => t.ContactPartyId == partyId || t.CoOwners.Any(c => c.PartyId == partyId));
        }

        if (kind is not null)
        {
            var domainKind = ToDomain(kind.Value);
            query = query.Where(t => t.Kind == domainKind);
        }

        if (activeOn is not null)
        {
            query = query.Where(t => t.FromDate <= activeOn && (t.ToDate == null || t.ToDate >= activeOn));
        }

        var total = await query.CountAsync(cancellationToken);
        var ordered = (list.Sort, list.Descending) switch
        {
            ("fromDate", false) => query.OrderBy(t => t.FromDate).ThenBy(t => t.Id),
            ("fromDate", true) => query.OrderByDescending(t => t.FromDate).ThenByDescending(t => t.Id),
            (_, false) => query.OrderBy(t => t.ModifiedAt ?? t.CreatedAt).ThenBy(t => t.Id),
            (_, true) => query.OrderByDescending(t => t.ModifiedAt ?? t.CreatedAt).ThenByDescending(t => t.Id),
        };
        var tenures = await ordered.Skip(list.Skip).Take(list.PageSize).Include(t => t.CoOwners).ToListAsync(cancellationToken);
        return new PagedList<TenureSummary>(await DescribeAsync(tenures, cancellationToken), list.Page, list.PageSize, total);
    }

    public async Task<Result<TenureSummary>> GetAsync(long id, CancellationToken cancellationToken)
    {
        var tenure = await db.Tenures.AsNoTracking()
            .Where((await scopes.GetAsync(cancellationToken)).TenureFilter())
            .Include(t => t.CoOwners)
            .SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
        return tenure is null ? PeopleResults.NotFound : (await DescribeAsync([tenure], cancellationToken))[0];
    }

    public async Task<Result<CreateTenureResponse>> CreateAsync(CreateTenureRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var check = Build(request);
        if (!check.IsSuccess)
        {
            return Result.Failure<CreateTenureResponse>(check.Errors);
        }

        return await OverlapSafeAsync(
            async token =>
            {
                var tenures = Build(request).Value;
                var errors = await CheckReferencesAsync(request.ApartmentId, tenures[0], token);
                if (errors.Count > 0)
                {
                    return Result.Failure<CreateTenureResponse>(errors);
                }

                foreach (var tenure in tenures)
                {
                    if (await OverlapsAsync(tenure, token))
                    {
                        return new DomainError(PeopleErrors.TenureOverlap);
                    }
                }

                db.Tenures.AddRange(tenures);
                await db.SaveAsync(token);
                foreach (var tenure in tenures)
                {
                    audit.Record("people.tenure_created", nameof(Tenure), tenure.Id, Changes(tenure));
                }

                await db.SaveAsync(token);
                return new CreateTenureResponse(await DescribeAsync(tenures, token));
            },
            cancellationToken);
    }

    public Task<Result<TenureSummary>> UpdateAsync(long id, UpdateTenureRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeAsync(
            id,
            "people.tenure_updated",
            tenure => tenure.Change(request.FromDate, request.ToDate, request.ContactPartyId, Shares(request.CoOwners)),
            cancellationToken);
    }

    public Task<Result<TenureSummary>> EndAsync(long id, EndTenureRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeAsync(id, "people.tenure_ended", tenure => tenure.End(request.ToDate), cancellationToken);
    }

    private static Result<List<Tenure>> Build(CreateTenureRequest request)
    {
        if (request.Kind == Contracts.People.TenureKind.Residency)
        {
            if (request.OwnerOccupied)
            {
                return new DomainError(PeopleErrors.NotApplicable, "ownerOccupied");
            }

            var residency = Tenure.CreateResidency(request.ApartmentId, request.FromDate, request.ToDate, request.ContactPartyId);
            return residency.IsSuccess ? new List<Tenure> { residency.Value } : Result.Failure<List<Tenure>>(residency.Errors);
        }

        var ownership = Tenure.CreateOwnership(request.ApartmentId, request.FromDate, request.ToDate, Shares(request.CoOwners));
        if (!ownership.IsSuccess)
        {
            return Result.Failure<List<Tenure>>(ownership.Errors);
        }

        var tenures = new List<Tenure> { ownership.Value };
        if (request.OwnerOccupied)
        {
            // An owner-occupied apartment has both tenures (FR-4): the owners' debts and the residents' stay apart.
            tenures.Add(Tenure.CreateResidency(request.ApartmentId, request.FromDate, request.ToDate, ownership.Value.MainOwnerId()).Value);
        }

        return tenures;
    }

    private static List<CoOwnerShare>? Shares(IReadOnlyList<Contracts.People.CoOwnerShare>? shares) =>
        shares?.Select(s => new CoOwnerShare(s.PartyId, s.SharePercent)).ToList();

    private static TenureKind ToDomain(Contracts.People.TenureKind kind) =>
        kind == Contracts.People.TenureKind.Ownership ? TenureKind.Ownership : TenureKind.Residency;

    private static object Changes(Tenure tenure) => new
    {
        tenure.ApartmentId,
        Kind = tenure.Kind.ToString(),
        tenure.FromDate,
        tenure.ToDate,
        tenure.ContactPartyId,
        CoOwners = tenure.CoOwners.Select(c => new { c.PartyId, c.SharePercent }),
    };

    private async Task<Result<TenureSummary>> ChangeAsync(
        long id,
        string action,
        Func<Tenure, IReadOnlyList<DomainError>> change,
        CancellationToken cancellationToken) =>
        await OverlapSafeAsync<TenureSummary>(
            async token =>
            {
                var tenure = await db.Tenures.Include(t => t.CoOwners).SingleOrDefaultAsync(t => t.Id == id, token);
                if (tenure is null)
                {
                    return PeopleResults.NotFound;
                }

                var before = Changes(tenure);
                var errors = change(tenure);
                if (errors.Count == 0)
                {
                    errors = await CheckReferencesAsync(tenure.ApartmentId, tenure, token);
                }

                if (errors.Count > 0)
                {
                    return Result.Failure<TenureSummary>(errors);
                }

                if (await OverlapsAsync(tenure, token))
                {
                    return new DomainError(PeopleErrors.TenureOverlap);
                }

                await db.SaveAsync(token);
                audit.Record(action, nameof(Tenure), tenure.Id, new { Before = before, After = Changes(tenure) });
                await db.SaveAsync(token);
                return (await DescribeAsync([tenure], token))[0];
            },
            cancellationToken);

    /// <summary>The apartment and every named person must exist; unknown ids are field errors.</summary>
    private async Task<List<DomainError>> CheckReferencesAsync(long apartmentId, Tenure tenure, CancellationToken cancellationToken)
    {
        var errors = new List<DomainError>();
        if (!await db.Apartments.AsNoTracking().AnyAsync(a => a.Id == apartmentId, cancellationToken))
        {
            errors.Add(new DomainError(PeopleErrors.UnknownReference, "apartmentId"));
        }

        var partyIds = tenure.CoOwners.Select(c => c.PartyId).Append(tenure.ContactPartyId ?? 0).Where(id => id != 0).Distinct().ToList();
        var known = await db.Parties.AsNoTracking().Where(p => partyIds.Contains(p.Id)).Select(p => p.Id).ToListAsync(cancellationToken);
        if (tenure.ContactPartyId is { } contact && !known.Contains(contact))
        {
            errors.Add(new DomainError(PeopleErrors.UnknownReference, "contactPartyId"));
        }

        var index = 0;
        foreach (var coOwner in tenure.CoOwners)
        {
            if (!known.Contains(coOwner.PartyId))
            {
                errors.Add(new DomainError(PeopleErrors.UnknownReference, $"coOwners[{index}].partyId"));
            }

            index++;
        }

        return errors;
    }

    private Task<bool> OverlapsAsync(Tenure tenure, CancellationToken cancellationToken) =>
        db.Tenures.AsNoTracking().AnyAsync(
            t => t.Id != tenure.Id
                && t.ApartmentId == tenure.ApartmentId
                && t.Kind == tenure.Kind
                && (t.ToDate == null || t.ToDate >= tenure.FromDate)
                && (tenure.ToDate == null || t.FromDate <= tenure.ToDate),
            cancellationToken);

    private async Task<IReadOnlyList<TenureSummary>> DescribeAsync(IReadOnlyCollection<Tenure> tenures, CancellationToken cancellationToken)
    {
        var apartmentIds = tenures.Select(t => t.ApartmentId).Distinct().ToList();
        var numbers = await db.Apartments.AsNoTracking()
            .Where(a => apartmentIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => new { a.BlockId, a.Number }, cancellationToken);
        var blocks = await ShownBlocks.ByIdAsync(db, cancellationToken);
        var partyIds = tenures.SelectMany(t => t.CoOwners.Select(c => c.PartyId).Append(t.ContactPartyId ?? 0)).Distinct().ToList();
        var names = await db.Parties.AsNoTracking()
            .Where(p => partyIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.DisplayName, cancellationToken);
        return [.. tenures.Select(t => new TenureSummary(
            t.Id,
            t.ApartmentId,
            ApartmentLabel.Of(blocks.Find(numbers[t.ApartmentId].BlockId)?.Name, numbers[t.ApartmentId].Number),
            t.Kind == TenureKind.Ownership ? Contracts.People.TenureKind.Ownership : Contracts.People.TenureKind.Residency,
            t.FromDate,
            t.ToDate,
            t.ContactPartyId,
            t.ContactPartyId is { } contact ? names[contact] : null,
            [.. t.CoOwners.OrderByDescending(c => c.SharePercent).ThenBy(c => c.PartyId)
                .Select(c => new CoOwnerItem(c.PartyId, names[c.PartyId], c.SharePercent))]))];
    }

    /// <summary>Runs a command in one transaction; a concurrent overlapping write still gives the domain error.</summary>
    private async Task<Result<T>> OverlapSafeAsync<T>(Func<CancellationToken, Task<Result<T>>> work, CancellationToken cancellationToken)
    {
        try
        {
            return await db.InTransactionAsync(work, cancellationToken);
        }
        catch (DbUpdateException e) when (db.IsOverlapViolation(e, OverlapConstraint))
        {
            return new DomainError(PeopleErrors.TenureOverlap);
        }
    }
}
