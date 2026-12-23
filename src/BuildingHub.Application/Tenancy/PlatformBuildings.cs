using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Tenancy;

/// <summary>
/// The administrator's view of the buildings (R-0023 FR-9, FR-10): the list, buildings without a route included, one
/// building's details and route history, and suspending, reactivating and archiving. The administrator reads every
/// building (ADR 0020, revised 2026-12-14), so the counts read across buildings. Status changes are audited in the
/// building's own chain, where its manager sees them.
/// </summary>
public sealed class PlatformBuildings(IAppDb db, IUserAccounts accounts, AuditLog audit, TenantScope scope, TimeProvider clock)
{
    public const int SearchMaxLength = 100;

    public async Task<Result<PagedList<PlatformBuildingSummary>>> ListAsync(
        string? search,
        string? status,
        int? page,
        int? pageSize,
        CancellationToken cancellationToken)
    {
        var errors = new List<DomainError>();
        var parsed = ListQuery.Parse(null, null, page, pageSize);
        errors.AddRange(parsed.Errors);
        TenantStatus? wanted = null;
        if (status is not null)
        {
            if (Enum.TryParse<TenantStatus>(status, ignoreCase: true, out var value) && Enum.IsDefined(value))
            {
                wanted = value;
            }
            else
            {
                errors.Add(new DomainError(TextRules.InvalidFormat, "status"));
            }
        }

        var text = PersianText.SearchPhrase(search);
        if (text.Length > SearchMaxLength)
        {
            errors.Add(new DomainError(TextRules.TooLong, "search"));
        }

        if (errors.Count > 0)
        {
            return Result.Failure<PagedList<PlatformBuildingSummary>>(errors);
        }

        var query = Rows();
        if (wanted is { } only)
        {
            query = query.Where(r => r.Tenant.Status == only);
        }

        if (text.Length > 0)
        {
            var lower = text.ToLowerInvariant();
            query = query.Where(r => r.Name.Replace(PersianText.HalfSpace, " ").Contains(text) || (r.Tenant.Route != null && r.Tenant.Route.Contains(lower)));
        }

        var list = parsed.Value;
        var total = await query.CountAsync(cancellationToken);
        var rows = await query.OrderBy(r => r.Name).ThenBy(r => r.Tenant.Id).Skip(list.Skip).Take(list.PageSize).ToListAsync(cancellationToken);
        var summaries = await SummarizeAsync(rows, cancellationToken);
        return new PagedList<PlatformBuildingSummary>(summaries, list.Page, list.PageSize, total);
    }

    public async Task<Result<PlatformBuildingDetails>> GetAsync(long tenantId, CancellationToken cancellationToken)
    {
        var row = await Rows().SingleOrDefaultAsync(r => r.Tenant.Id == tenantId, cancellationToken);
        if (row is null)
        {
            return new DomainError(ErrorCodes.NotFound);
        }

        var summary = (await SummarizeAsync([row], cancellationToken))[0];
        var routes = await db.TenantRoutes.AsNoTracking()
            .Where(r => r.TenantId == tenantId)
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .ToListAsync(cancellationToken);
        var tenant = row.Tenant;
        return new PlatformBuildingDetails(
            summary,
            tenant.StatusReason,
            tenant.ArchivedAt,
            tenant.DeleteAfter,
            [.. routes.Select(r => new BuildingRouteItem(r.Route, r.Route == tenant.Route && r.RedirectRemovedAt == null, r.CreatedAt, r.RedirectRemovedAt))],
            tenant.SuspendedAt,
            tenant.ReadOnlyUntil,
            tenant.MaxFileKilobytes);
    }

    /// <summary>Makes the building read-only for its members for the read-only period, then closes it to them until it
    /// is reactivated; nothing is deleted.</summary>
    public Task<Result<PlatformBuildingDetails>> SuspendAsync(long tenantId, SuspendBuildingRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var now = clock.GetUtcNow();
        return ChangeStatusAsync(
            tenantId,
            "tenancy.building_suspended",
            t => t.Suspend(input.Reason, input.ReadOnlyDays, now),
            t => new { t.StatusReason, t.ReadOnlyUntil },
            cancellationToken);
    }

    /// <summary>Changes a suspended building's read-only period, counted from the day it was suspended.</summary>
    public Task<Result<PlatformBuildingDetails>> ChangeSuspensionPeriodAsync(long tenantId, SuspensionPeriodRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return ChangeStatusAsync(
            tenantId,
            "tenancy.building_suspension_changed",
            t => t.ChangeReadOnlyPeriod(input.ReadOnlyDays),
            t => new { input.ReadOnlyDays, t.ReadOnlyUntil },
            cancellationToken);
    }

    /// <summary>Sets the largest file the building's records take, or the default again (R-0017 FR-1).</summary>
    public Task<Result<PlatformBuildingDetails>> ChangeFileLimitAsync(long tenantId, FileLimitRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return ChangeStatusAsync(
            tenantId,
            "tenancy.building_file_limit_changed",
            t => t.ChangeFileLimit(input.MaxFileKilobytes),
            t => new { t.MaxFileKilobytes },
            cancellationToken);
    }

    public Task<Result<PlatformBuildingDetails>> ReactivateAsync(long tenantId, CancellationToken cancellationToken) =>
        ChangeStatusAsync(tenantId, "tenancy.building_reactivated", t => t.Reactivate(), _ => null, cancellationToken);

    /// <summary>Makes the building read-only for its members and due for deletion after the retention period.</summary>
    public Task<Result<PlatformBuildingDetails>> ArchiveAsync(long tenantId, ArchiveBuildingRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var now = clock.GetUtcNow();
        return ChangeStatusAsync(tenantId, "tenancy.building_archived", t => t.Archive(input.RetentionYears, now), t => new { input.RetentionYears, t.DeleteAfter }, cancellationToken);
    }

    private async Task<Result<PlatformBuildingDetails>> ChangeStatusAsync(
        long tenantId,
        string action,
        Func<Tenant, Result<TenantStatus>> change,
        Func<Tenant, object?> details,
        CancellationToken cancellationToken)
    {
        var changed = await db.InTransactionAsync<TenantStatus>(
            async token =>
            {
                var tenant = await db.Tenants.SingleOrDefaultAsync(t => t.Id == tenantId, token);
                if (tenant is null)
                {
                    return new DomainError(ErrorCodes.NotFound);
                }

                var from = tenant.Status;
                var result = change(tenant);
                if (!result.IsSuccess)
                {
                    return result;
                }

                scope.Enter(tenant.Id, tenant.Route);
                audit.Record(action, nameof(Tenant), tenant.Id, new { From = from.ToString(), To = result.Value.ToString(), Details = details(tenant) });
                await db.SaveAsync(token);
                return result;
            },
            cancellationToken);
        return changed.IsSuccess ? await GetAsync(tenantId, cancellationToken) : Result.Failure<PlatformBuildingDetails>(changed.Errors);
    }

    /// <summary>Every building with its name, read across buildings for the administrator.</summary>
    private IQueryable<BuildingRow> Rows() =>
        from t in db.Tenants.AsNoTracking()
        join b in db.Buildings.IgnoreQueryFilters().AsNoTracking() on t.Id equals b.TenantId
        select new BuildingRow { Tenant = t, Name = b.Name };

    private async Task<List<PlatformBuildingSummary>> SummarizeAsync(IReadOnlyList<BuildingRow> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(r => r.Tenant.Id).ToList();
        var apartments = await db.Apartments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => ids.Contains(a.TenantId) && a.IsActive)
            .GroupBy(a => a.TenantId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);

        // Members are the accounts with an active membership of the building (ADR 0021 point 1).
        var terms = await db.ManagementTerms.IgnoreQueryFilters().AsNoTracking()
            .Where(t => ids.Contains(t.TenantId) && t.EndedAt == null)
            .Select(t => new { t.TenantId, t.UserId })
            .ToListAsync(cancellationToken);
        var members = await db.Memberships.IgnoreQueryFilters().AsNoTracking()
            .Where(m => ids.Contains(m.TenantId) && m.Status == MembershipStatus.Active)
            .GroupBy(m => m.TenantId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);

        var storage = await db.StoredFiles.IgnoreQueryFilters().AsNoTracking()
            .Where(f => f.TenantId != null && ids.Contains(f.TenantId.Value))
            .GroupBy(f => f.TenantId!.Value)
            .Select(g => new { g.Key, Bytes = g.Sum(f => f.Size) })
            .ToDictionaryAsync(g => g.Key, g => g.Bytes, cancellationToken);

        var managerOf = terms.GroupBy(t => t.TenantId).ToDictionary(g => g.Key, g => g.First().UserId);
        var managers = await accounts.FindManyAsync([.. managerOf.Values.Distinct()], cancellationToken);
        return [.. rows.Select(r =>
        {
            var manager = managerOf.TryGetValue(r.Tenant.Id, out var managerId) ? managers.GetValueOrDefault(managerId) : null;
            return new PlatformBuildingSummary(
                r.Tenant.Id,
                r.Tenant.Route,
                r.Name,
                Enum.Parse<BuildingStatus>(r.Tenant.Status.ToString()),
                manager?.DisplayName,
                apartments.GetValueOrDefault(r.Tenant.Id),
                members.GetValueOrDefault(r.Tenant.Id),
                storage.GetValueOrDefault(r.Tenant.Id),
                manager?.LastSignInAt);
        })];
    }

    /// <summary>A building and its name; a class with an initializer, so queries can still filter on it.</summary>
    private sealed class BuildingRow
    {
        public required Tenant Tenant { get; init; }

        public required string Name { get; init; }
    }
}
