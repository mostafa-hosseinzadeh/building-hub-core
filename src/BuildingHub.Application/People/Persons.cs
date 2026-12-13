using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.People;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.People;

/// <summary>People the manager records (R-0002 FR-1). The endpoints allow writes to the active manager only; reads
/// follow the user's <see cref="DataScope"/>: outside the manager and the auditor, people from visible tenures, with
/// contact details only for the user's own record (R-0004 FR-4, FR-5).</summary>
public sealed class Persons(IAppDb db, AuditLog audit, DataScopes scopes)
{
    public const int SearchMaxLength = 100;

    /// <summary>Lists people, optionally those whose name, phone or email contains <paramref name="search"/>.
    /// <paramref name="sort"/> is <c>name</c> or <c>changedAt</c> (default, newest first).</summary>
    public async Task<Result<PagedList<PersonSummary>>> ListAsync(
        string? search,
        string? sort,
        string? dir,
        int? page,
        int? pageSize,
        CancellationToken cancellationToken)
    {
        var parsed = ListQuery.Parse(sort, dir, page, pageSize, "name");
        if (!parsed.IsSuccess)
        {
            return Result.Failure<PagedList<PersonSummary>>(parsed.Errors);
        }

        var list = parsed.Value;
        var scope = await scopes.GetAsync(cancellationToken);
        var query = Visible(scope);
        var term = search?.Trim() ?? "";
        if (term.Length > SearchMaxLength)
        {
            return new DomainError(TextRules.TooLong, "search");
        }

        if (term.Length > 0)
        {
            var lower = term.ToLowerInvariant();
            // Contact details are searched only by users who may see them.
            var contacts = scope.All;
            var phone = contacts ? Domain.Access.AccountRules.NormalizePhone(term) : null;
            // ToLower is translated to SQL LOWER; the culture overloads the analyzers ask for are not translatable.
#pragma warning disable CA1304, CA1311, CA1862
            query = query.Where(p => p.DisplayName.ToLower().Contains(lower)
                || (contacts && p.Email != null && p.Email.ToLower().Contains(lower))
                || (phone != null && p.Phone == phone));
#pragma warning restore CA1304, CA1311, CA1862
        }

        var total = await query.CountAsync(cancellationToken);
        var ordered = (list.Sort, list.Descending) switch
        {
            ("name", false) => query.OrderBy(p => p.DisplayName).ThenBy(p => p.Id),
            ("name", true) => query.OrderByDescending(p => p.DisplayName).ThenByDescending(p => p.Id),
            (_, false) => query.OrderBy(p => p.ModifiedAt ?? p.CreatedAt).ThenBy(p => p.Id),
            (_, true) => query.OrderByDescending(p => p.ModifiedAt ?? p.CreatedAt).ThenByDescending(p => p.Id),
        };
        var people = await ordered.Skip(list.Skip).Take(list.PageSize).ToListAsync(cancellationToken);
        return new PagedList<PersonSummary>([.. people.Select(p => Summarize(p, scope))], list.Page, list.PageSize, total);
    }

    public async Task<Result<PersonSummary>> GetAsync(long id, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(cancellationToken);
        return await Visible(scope).SingleOrDefaultAsync(p => p.Id == id, cancellationToken) is { } person
            ? Summarize(person, scope)
            : PeopleResults.NotFound;
    }

    public async Task<Result<PersonSummary>> CreateAsync(SavePersonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var check = Person.Create(request.DisplayName, request.Phone, request.Email);
        if (!check.IsSuccess)
        {
            return Result.Failure<PersonSummary>(check.Errors);
        }

        return await db.InTransactionAsync<PersonSummary>(
            async token =>
            {
                var person = Person.Create(request.DisplayName, request.Phone, request.Email).Value;
                db.Persons.Add(person);
                await db.SaveAsync(token);
                // Personal data stays out of the audit trail; the event names the person by id.
                audit.Record("people.person_created", nameof(Person), person.Id, new { HasPhone = person.Phone is not null, HasEmail = person.Email is not null });
                await db.SaveAsync(token);
                return Summarize(person);
            },
            cancellationToken);
    }

    public Task<Result<PersonSummary>> UpdateAsync(long id, SavePersonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return db.InTransactionAsync<PersonSummary>(
            async token =>
            {
                var person = await db.Persons.SingleOrDefaultAsync(p => p.Id == id, token);
                if (person is null)
                {
                    return PeopleResults.NotFound;
                }

                var before = (person.DisplayName, person.Phone, person.Email);
                var errors = person.Change(request.DisplayName, request.Phone, request.Email);
                if (errors.Count > 0)
                {
                    return Result.Failure<PersonSummary>(errors);
                }

                var changed = new List<string>();
                if (before.DisplayName != person.DisplayName)
                {
                    changed.Add("displayName");
                }

                if (before.Phone != person.Phone)
                {
                    changed.Add("phone");
                }

                if (before.Email != person.Email)
                {
                    changed.Add("email");
                }

                if (changed.Count == 0)
                {
                    return Summarize(person);
                }

                await db.SaveAsync(token);
                audit.Record("people.person_updated", nameof(Person), person.Id, new { Fields = changed });
                await db.SaveAsync(token);
                return Summarize(person);
            },
            cancellationToken);
    }

    private static PersonSummary Summarize(Person person) => Summarize(person, DataScope.Everything);

    private static PersonSummary Summarize(Person person, DataScope scope) => scope.SeesContactsOf(person.Id)
        ? new(person.Id, person.DisplayName, person.Phone, person.Email, person.UserAccountId is not null, scope.All ? person.UserAccountId : null)
        : new(person.Id, person.DisplayName, null, null, false, null);

    /// <summary>The people the scope shows: everyone, or the user's own records and the people of visible tenures.</summary>
    private IQueryable<Person> Visible(DataScope scope)
    {
        var persons = db.Persons.AsNoTracking();
        if (scope.All)
        {
            return persons;
        }

        var own = scope.OwnPersonIds.ToList();
        var tenures = db.Tenures.AsNoTracking().Where(scope.TenureFilter());
        return persons.Where(p => own.Contains(p.Id)
            || tenures.Any(t => t.ContactPersonId == p.Id || t.CoOwners.Any(c => c.PersonId == p.Id)));
    }
}

internal static class PeopleResults
{
    public static readonly DomainError NotFound = new(Contracts.Errors.ErrorCodes.NotFound);

    /// <summary>Today in the building's time zone.</summary>
    public static async Task<DateOnly> TodayAsync(this IAppDb db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var building = await db.Buildings.AsNoTracking().SingleAsync(cancellationToken);
        return building.DateOf(clock.GetUtcNow());
    }
}
