using System.Linq.Expressions;
using BuildingHub.Application.Common;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Access;

/// <summary>A period of days, inclusive; <see cref="To"/> is null while it runs.</summary>
public sealed record DateWindow(DateOnly From, DateOnly? To)
{
    public bool Overlaps(DateOnly from, DateOnly? to) => DatedPeriod.Overlaps(From, To, from, to);

    /// <summary>Joins overlapping and touching windows, in date order.</summary>
    public static IReadOnlyList<DateWindow> Merge(IEnumerable<DateWindow> windows)
    {
        var merged = new List<DateWindow>();
        foreach (var window in windows.OrderBy(w => w.From))
        {
            var last = merged.Count > 0 ? merged[^1] : null;
            if (last is not null && (last.To is null || window.From <= last.To.Value.AddDays(1)))
            {
                merged[^1] = last with { To = last.To is null || window.To is null ? null : Max(last.To.Value, window.To.Value) };
            }
            else
            {
                merged.Add(window);
            }
        }

        return merged;
    }

    /// <summary>The parts of <paramref name="from"/>–<paramref name="to"/> inside <paramref name="windows"/>, which
    /// must be merged.</summary>
    public static IEnumerable<DateWindow> Clip(DateOnly from, DateOnly? to, IReadOnlyList<DateWindow> windows)
    {
        ArgumentNullException.ThrowIfNull(windows);
        foreach (var window in windows.Where(w => w.Overlaps(from, to)))
        {
            yield return new DateWindow(
                Max(from, window.From),
                (to, window.To) switch
                {
                    (null, var end) => end,
                    (var end, null) => end,
                    (DateOnly a, DateOnly b) => a < b ? a : b,
                });
        }
    }

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;
}

/// <summary>One of the user's own tenures, the source of their owner or resident access (R-0004 FR-5).</summary>
public sealed record TenureWindow(long TenureId, long ApartmentId, DateOnly From, DateOnly? To);

/// <summary>
/// What the signed-in user may read of people and occupancy (R-0004 FR-4 to FR-6, docs/security/README.md):
/// <list type="bullet">
/// <item>the active manager, the auditor and the administrator: everything, with contact details;</item>
/// <item>a past manager: what overlaps their terms, by the building's dates, without contact details;</item>
/// <item>an owner or resident: their own tenures, and each tenure's apartment within its dates, with contact details
/// of their own person record only.</item>
/// </list>
/// A user with several roles sees the union. Records outside the scope are answered as not found.
/// </summary>
public sealed class DataScope
{
    private DataScope(bool all, IReadOnlyList<DateWindow> terms, IReadOnlyList<TenureWindow> tenures, IReadOnlySet<long> ownPartyIds)
    {
        All = all;
        Terms = terms;
        Tenures = tenures;
        OwnPartyIds = ownPartyIds;
    }

    public static DataScope Everything { get; } = new(true, [], [], new HashSet<long>());

    public bool All { get; }

    /// <summary>The past manager's terms, merged.</summary>
    public IReadOnlyList<DateWindow> Terms { get; }

    public IReadOnlyList<TenureWindow> Tenures { get; }

    /// <summary>The person records linked to the user's account.</summary>
    public IReadOnlySet<long> OwnPartyIds { get; }

    public static DataScope Limited(IEnumerable<DateWindow> terms, IEnumerable<TenureWindow> tenures, IEnumerable<long> ownPartyIds) =>
        new(false, DateWindow.Merge(terms), [.. tenures], ownPartyIds.ToHashSet());

    /// <summary>Contact details (phone, email) of <paramref name="partyId"/> may be shown.</summary>
    public bool SeesContactsOf(long partyId) => All || OwnPartyIds.Contains(partyId);

    /// <summary>The days of <paramref name="apartmentId"/> the user may see, merged; one open window for everything.</summary>
    public IReadOnlyList<DateWindow> WindowsFor(long apartmentId) => All
        ? [new DateWindow(DateOnly.MinValue, null)]
        : DateWindow.Merge(Terms.Concat(Tenures.Where(t => t.ApartmentId == apartmentId).Select(t => new DateWindow(t.From, t.To))));

    /// <summary>The tenures the user may see: their own, and those overlapping their terms as past manager.</summary>
    public Expression<Func<Tenure, bool>> TenureFilter()
    {
        if (All)
        {
            return t => true;
        }

        var ids = Tenures.Select(t => t.TenureId).ToList();
        Expression<Func<Tenure, bool>> filter = t => ids.Contains(t.Id);
        foreach (var term in Terms)
        {
            var from = term.From;
            if (term.To is { } to)
            {
                filter = filter.Or(t => t.FromDate <= to && (t.ToDate == null || t.ToDate >= from));
            }
            else
            {
                filter = filter.Or(t => t.ToDate == null || t.ToDate >= from);
            }
        }

        return filter;
    }
}

/// <summary>Works out the <see cref="DataScope"/> of the current request once.</summary>
public sealed class DataScopes(IAppDb db, IRequestContext request, TimeProvider clock)
{
    private DataScope? _scope;

    public async Task<DataScope> GetAsync(CancellationToken cancellationToken)
    {
        if (_scope is not null)
        {
            return _scope;
        }

        var roles = request.Roles;
        // The administrator reads every building, as the auditor does (ADR 0020, revised 2026-12-14).
        if (roles.Contains(Role.Manager) || roles.Contains(Role.Auditor) || roles.Contains(Role.Administrator))
        {
            return _scope = DataScope.Everything;
        }

        var userId = request.UserId;
        var building = await db.Buildings.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (userId is null || building is null)
        {
            return _scope = DataScope.Limited([], [], []);
        }

        var terms = new List<DateWindow>();
        if (roles.Contains(Role.PastManager))
        {
            var closed = await db.ManagementTerms.AsNoTracking()
                .Where(t => t.UserId == userId && t.EndedAt != null)
                .Select(t => new { t.StartedAt, t.EndedAt })
                .ToListAsync(cancellationToken);
            terms.AddRange(closed.Select(t => new DateWindow(building.DateOf(t.StartedAt), building.DateOf(t.EndedAt!.Value))));
        }

        var ownParties = await OwnPartiesAsync(userId.Value, cancellationToken);
        var tenures = roles.Contains(Role.Owner) || roles.Contains(Role.Resident)
            ? await TenuresOfAsync(ownParties, building.DateOf(clock.GetUtcNow()), cancellationToken)
            : [];
        return _scope = DataScope.Limited(terms, tenures, ownParties);
    }

    /// <summary>The user's own tenures that have begun, whatever else their roles let them read: a manager who lives in the
    /// building has them too.</summary>
    public async Task<IReadOnlyList<TenureWindow>> OwnTenuresAsync(CancellationToken cancellationToken)
    {
        if (request.UserId is not { } userId)
        {
            return [];
        }

        var building = await db.Buildings.AsNoTracking().SingleAsync(cancellationToken);
        return await TenuresOfAsync(await OwnPartiesAsync(userId, cancellationToken), building.DateOf(clock.GetUtcNow()), cancellationToken);
    }

    private Task<List<long>> OwnPartiesAsync(long userId, CancellationToken cancellationToken) => db.Parties.AsNoTracking()
        .Where(p => p.PersonId != null && db.VerifiedPersons.Any(v => v.Id == p.PersonId && v.UserAccountId == userId))
        .Select(p => p.Id)
        .ToListAsync(cancellationToken);

    private async Task<List<TenureWindow>> TenuresOfAsync(List<long> parties, DateOnly today, CancellationToken cancellationToken) => parties.Count == 0
        ? []
        : await db.Tenures.AsNoTracking()
            .Where(t => t.FromDate <= today
                && ((t.ContactPartyId != null && parties.Contains(t.ContactPartyId.Value)) || t.CoOwners.Any(c => parties.Contains(c.PartyId))))
            .Select(t => new TenureWindow(t.Id, t.ApartmentId, t.FromDate, t.ToDate))
            .ToListAsync(cancellationToken);
}

internal static class PredicateExtensions
{
    /// <summary>Joins two predicates with OR, in a form EF Core translates.</summary>
    public static Expression<Func<T, bool>> Or<T>(this Expression<Func<T, bool>> left, Expression<Func<T, bool>> right)
    {
        var parameter = left.Parameters[0];
        var body = new Replace(right.Parameters[0], parameter).Visit(right.Body);
        return Expression.Lambda<Func<T, bool>>(Expression.OrElse(left.Body, body), parameter);
    }

    private sealed class Replace(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}
