using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.People;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Identity;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Platform;
using Microsoft.EntityFrameworkCore;
using CoOwnerShare = BuildingHub.Domain.People.CoOwnerShare;
using DomainPartyKind = BuildingHub.Domain.People.PartyKind;
using PartyKind = BuildingHub.Contracts.People.PartyKind;
using TenureKind = BuildingHub.Domain.People.TenureKind;

namespace BuildingHub.Application.People;

/// <summary>A building's records of people and companies (ADR 0021, revised; R-0002 FR-1, R-0023 FR-6). The endpoints
/// allow writes to the active manager only; reads follow the user's <see cref="DataScope"/>: outside the manager and
/// the auditor, the records of visible tenures, with contact details only for the user's own record (R-0004 FR-4,
/// FR-5). Nothing here searches or lists records outside the building; the only look outside it is
/// <see cref="LookUpAsync"/>, which answers for one exact mobile with a name.</summary>
public sealed class Parties(IAppDb db, AuditLog audit, DataScopes scopes, IRequestContext request, TimeProvider clock, TotpStepUp totp, ServiceProviders providers)
{
    public const int SearchMaxLength = 100;

    /// <summary>The primary key of <c>Identity.MobileLookupDay</c>, hit when two first lookups of a day race.</summary>
    public const string LookupDayKey = "PK_MobileLookupDay";

    /// <summary>Lists records, optionally those whose name, mobile, national code or email matches
    /// <paramref name="search"/>. <paramref name="sort"/> is <c>name</c> or <c>changedAt</c> (default, newest
    /// first).</summary>
    public async Task<Result<PagedList<PartySummary>>> ListAsync(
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
            return Result.Failure<PagedList<PartySummary>>(parsed.Errors);
        }

        var list = parsed.Value;
        var scope = await scopes.GetAsync(cancellationToken);
        var query = Visible(scope);
        var term = PersianText.SearchPhrase(search);
        if (term.Length > SearchMaxLength)
        {
            return new DomainError(TextRules.TooLong, "search");
        }

        if (term.Length > 0)
        {
            var lower = term.ToLowerInvariant();
            var key = PersianText.SearchKey(term);
            // Contact details are searched only by users who may see them.
            var contacts = scope.All;
            var mobile = contacts ? AccountRules.NormalizePhone(term) : null;
            var code = contacts ? NationalNumbers.NormalizeNationalCode(term) ?? NationalNumbers.NormalizeLegalId(term) : null;
            // ToLower is translated to SQL LOWER; the culture overloads the analyzers ask for are not translatable.
#pragma warning disable CA1304, CA1311, CA1862
            query = query.Where(p => (key != "" && p.SearchName.Contains(key))
                || (contacts && p.Email != null && p.Email.ToLower().Contains(lower))
                || (mobile != null && p.Mobile == mobile)
                || (code != null && p.NationalCode == code));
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
        var parties = await ordered.Skip(list.Skip).Take(list.PageSize).ToListAsync(cancellationToken);
        return new PagedList<PartySummary>([.. parties.Select(p => Summarize(p, scope))], list.Page, list.PageSize, total);
    }

    public async Task<Result<PartySummary>> GetAsync(long id, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(cancellationToken);
        return await Visible(scope).SingleOrDefaultAsync(p => p.Id == id, cancellationToken) is { } party
            ? Summarize(party, scope)
            : PeopleResults.NotFound;
    }

    public async Task<Result<SavePartyResponse>> CreateAsync(SavePartyRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var check = BuildingParty.Create(ToDomain(input));
        if (!check.IsSuccess)
        {
            return Result.Failure<SavePartyResponse>(check.Errors);
        }

        return await db.InTransactionAsync<SavePartyResponse>(
            async token =>
            {
                var party = BuildingParty.Create(ToDomain(input)).Value;
                db.Parties.Add(party);
                await db.SaveAsync(token);
                // Personal data stays out of the audit trail; the event names the record by id.
                audit.Record("parties.party_created", nameof(BuildingParty), party.Id, new
                {
                    party.Kind,
                    HasMobile = party.Mobile is not null,
                    HasNationalCode = party.NationalCode is not null,
                    HasEmail = party.Email is not null,
                });
                await db.SaveAsync(token);
                return await RespondAsync(party, token);
            },
            cancellationToken);
    }

    /// <summary>Changes a record; a linked record keeps its kind, name and mobile (R-0023 AC-7).</summary>
    public Task<Result<SavePartyResponse>> UpdateAsync(long id, SavePartyRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return db.InTransactionAsync<SavePartyResponse>(
            async token =>
            {
                var party = await db.Parties.SingleOrDefaultAsync(p => p.Id == id, token);
                if (party is null)
                {
                    return PeopleResults.NotFound;
                }

                var before = Fields(party);
                var errors = party.Change(ToDomain(input));
                if (errors.Count > 0)
                {
                    return Result.Failure<SavePartyResponse>(errors);
                }

                var after = Fields(party);
                var changed = before.Keys.Where(k => before[k] != after[k]).ToList();
                if (changed.Count > 0)
                {
                    if (changed.Contains("kind") && party.Kind == DomainPartyKind.Real)
                    {
                        // Contact people are a company's (R-0027 FR-3).
                        db.PartyContacts.RemoveRange(await db.PartyContacts.Where(c => c.PartyId == party.Id).ToListAsync(token));
                    }

                    await db.SaveAsync(token);
                    audit.Record("parties.party_updated", nameof(BuildingParty), party.Id, new { Fields = changed });
                    await db.SaveAsync(token);
                }

                return await RespondAsync(party, token);
            },
            cancellationToken);
    }

    /// <summary>
    /// Tells the manager whether a verified person holds <c>Mobile</c>, with that person's name only: no national code,
    /// buildings, roles or contacts (ADR 0021 point 3, fault 4). Exact numbers only. Each lookup is audited and counted
    /// against the user's daily limit, which the administrator sets (R-0023 AC-5).
    /// </summary>
    public async Task<Result<MobileLookupResponse>> LookUpAsync(MobileLookupRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var mobile = AccountRules.NormalizePhone(input.Mobile);
        if (mobile is null)
        {
            return new DomainError(string.IsNullOrWhiteSpace(input.Mobile) ? TextRules.Required : TextRules.InvalidFormat, "mobile");
        }

        var userId = request.UserId ?? throw new InvalidOperationException("A lookup needs a signed-in user.");
        var day = UserRoles.PlatformDate(clock.GetUtcNow());
        var limit = await db.PlatformSettings.AsNoTracking().Select(s => (int?)s.LookupLimitPerDay).SingleOrDefaultAsync(cancellationToken)
            ?? PlatformSettings.DefaultLookupLimit;
        await EnsureLookupDayAsync(userId, day, cancellationToken);
        return await db.InTransactionAsync<MobileLookupResponse>(
            async token =>
            {
                // Counted with one conditional update, so concurrent lookups never pass the limit.
                var counted = await db.MobileLookupDays
                    .Where(d => d.UserId == userId && d.Day == day && d.Count < limit)
                    .ExecuteUpdateAsync(s => s.SetProperty(d => d.Count, d => d.Count + 1), token);
                if (counted == 0)
                {
                    return new DomainError(PartyErrors.LookupLimit);
                }

                var used = await db.MobileLookupDays.Where(d => d.UserId == userId && d.Day == day).Select(d => d.Count).SingleAsync(token);
                var person = await db.VerifiedPersons.AsNoTracking().Where(p => p.Mobile == mobile)
                    .Select(p => new { p.FirstName, p.LastName })
                    .SingleOrDefaultAsync(token);
                audit.Record("parties.mobile_lookup", "Mobile", null, new { Mobile = AccountRules.MaskPhone(mobile), Found = person is not null });
                await db.SaveAsync(token);
                return new MobileLookupResponse(person is not null, person?.FirstName, person?.LastName, limit - used);
            },
            cancellationToken);
    }

    /// <summary>Merges a duplicate record into another of the same kind (ADR 0021 point 9): the tenures it is part of
    /// move to the survivor, adding up shares where both own the same apartment; its auditor assignments and its link
    /// move too, unless both are linked to different persons or hold the role for overlapping periods. The duplicate is
    /// deleted, with any acceptance of it that waited for confirmation. What makes it a service provider moves as well;
    /// a company, or a duplicate with payment details, needs a TOTP code for that (R-0027 FR-3, FR-7).</summary>
    public async Task<Result<PartySummary>> MergeAsync(long id, MergePartiesRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var codeChecked = false;
        var pair = await db.Parties.AsNoTracking().Where(p => p.Id == id || p.Id == input.IntoId).ToListAsync(cancellationToken);
        if (pair.Find(p => p.Id == id) is { } from && pair.Find(p => p.Id == input.IntoId) is { } into && CanMerge(from, into)
            && await NeedsCodeAsync(from, cancellationToken))
        {
            if (await totp.CheckAsync(new SecondFactor(input.TotpCode, input.ApprovalId, ApprovalPurpose.MergeParties, id), cancellationToken) is { } refused)
            {
                return refused;
            }

            codeChecked = true;
        }

        return await db.InTransactionAsync<PartySummary>(
            async token =>
            {
                var both = await db.Parties.Where(p => p.Id == id || p.Id == input.IntoId).ToListAsync(token);
                var duplicate = both.SingleOrDefault(p => p.Id == id);
                var survivor = both.SingleOrDefault(p => p.Id == input.IntoId);
                if (duplicate is null)
                {
                    return PeopleResults.NotFound;
                }

                if (survivor is null)
                {
                    return new DomainError(PeopleErrors.UnknownReference, "intoId");
                }

                if (!CanMerge(duplicate, survivor))
                {
                    return new DomainError(PartyErrors.MergeNotAllowed, "intoId");
                }

                if (!codeChecked && await NeedsCodeAsync(duplicate, token))
                {
                    // It got its first payment detail since the check above.
                    return new DomainError(TextRules.Required, "totpCode");
                }

                var tenures = await db.Tenures.Include(t => t.CoOwners)
                    .Where(t => t.ContactPartyId == duplicate.Id || t.CoOwners.Any(c => c.PartyId == duplicate.Id))
                    .ToListAsync(token);
                foreach (var tenure in tenures)
                {
                    var contact = tenure.ContactPartyId == duplicate.Id ? survivor.Id : tenure.ContactPartyId;
                    List<CoOwnerShare>? shares = tenure.Kind == TenureKind.Ownership
                        ? [.. tenure.CoOwners
                            .GroupBy(c => c.PartyId == duplicate.Id ? survivor.Id : c.PartyId)
                            .Select(g => new CoOwnerShare(g.Key, g.Sum(c => c.SharePercent)))]
                        : null;
                    var errors = tenure.Change(tenure.FromDate, tenure.ToDate, contact, shares);
                    if (errors.Count > 0)
                    {
                        return Result.Failure<PartySummary>(errors);
                    }
                }

                // Auditor assignments move too, unless the survivor already holds the role for an overlapping period.
                var assignments = await db.RoleAssignments.Where(a => a.PartyId == duplicate.Id).ToListAsync(token);
                var kept = await db.RoleAssignments.AsNoTracking().Where(a => a.PartyId == survivor.Id).ToListAsync(token);
                if (assignments.Any(a => kept.Any(k => k.Role == a.Role && DatedPeriod.Overlaps(k.FromDate, k.ToDate, a.FromDate, a.ToDate))))
                {
                    return new DomainError(PartyErrors.MergeNotAllowed, "intoId");
                }

                foreach (var assignment in assignments)
                {
                    assignment.MoveToParty(survivor.Id);
                }

                // The link moves to the survivor; the duplicate gives it up first, as a person is linked to one record.
                if (duplicate.PersonId is { } personId && survivor.PersonId is null)
                {
                    var person = await db.VerifiedPersons.SingleAsync(p => p.Id == personId, token);
                    duplicate.Unlink();
                    await db.SaveAsync(token);
                    survivor.Link(person.Id, person.FirstName, person.LastName, person.Mobile);
                }

                await providers.MoveAsync(duplicate, survivor, token);
                await db.SaveAsync(token);
                db.Parties.Remove(duplicate);
                await db.SaveAsync(token);
                audit.Record("parties.merged", nameof(BuildingParty), survivor.Id, new { From = duplicate.Id, Tenures = tenures.Count, Assignments = assignments.Count });
                await db.SaveAsync(token);
                return Summarize(survivor, DataScope.Everything);
            },
            cancellationToken);
    }

    /// <summary>Two records of one kind, not linked to different persons.</summary>
    private static bool CanMerge(BuildingParty duplicate, BuildingParty survivor) =>
        duplicate.Id != survivor.Id && duplicate.Kind == survivor.Kind
        && !(duplicate.PersonId is { } a && survivor.PersonId is { } b && a != b);

    /// <summary>The merge can change where the building pays.</summary>
    private async Task<bool> NeedsCodeAsync(BuildingParty duplicate, CancellationToken cancellationToken) =>
        duplicate.Kind == DomainPartyKind.Legal || await db.PaymentDetails.AnyAsync(d => d.PartyId == duplicate.Id, cancellationToken);

    private async Task EnsureLookupDayAsync(long userId, DateOnly day, CancellationToken cancellationToken)
    {
        if (await db.MobileLookupDays.AnyAsync(d => d.UserId == userId && d.Day == day, cancellationToken))
        {
            return;
        }

        var row = new MobileLookupDay(userId, day);
        db.MobileLookupDays.Add(row);
        try
        {
            await db.SaveAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, LookupDayKey))
        {
            // Another lookup of the same user created the day's row first.
        }
        finally
        {
            db.Detach(row);
        }
    }

    private async Task<SavePartyResponse> RespondAsync(BuildingParty party, CancellationToken cancellationToken) =>
        new(Summarize(party, DataScope.Everything), await SameNationalCodeAsync(db, party, cancellationToken));

    /// <summary>The building's other records of the same kind with the same national code, as a warning.</summary>
    internal static async Task<IReadOnlyList<PartyReference>> SameNationalCodeAsync(IAppDb db, BuildingParty party, CancellationToken cancellationToken) =>
        party.NationalCode is null
            ? []
            : await db.Parties.AsNoTracking()
                .Where(p => p.NationalCode == party.NationalCode && p.Kind == party.Kind && p.Id != party.Id)
                .OrderBy(p => p.Id)
                .Select(p => new PartyReference(p.Id, p.DisplayName))
                .ToListAsync(cancellationToken);

    internal static Dictionary<string, string?> Fields(BuildingParty party) => new()
    {
        ["kind"] = party.Kind.ToString(),
        ["firstName"] = party.FirstName,
        ["lastName"] = party.LastName,
        ["legalName"] = party.LegalName,
        ["mobile"] = party.Mobile,
        ["nationalCode"] = party.NationalCode,
        ["email"] = party.Email,
        ["phone"] = party.Phone,
        ["address"] = party.Address,
    };

    internal static PartyInput ToDomain(SavePartyRequest input) => new(
        (DomainPartyKind)input.Kind,
        input.FirstName,
        input.LastName,
        input.LegalName,
        input.Mobile,
        input.NationalCode,
        input.Email);

    internal static PartySummary Summarize(BuildingParty party, DataScope scope)
    {
        var contacts = scope.SeesContactsOf(party.Id);
        return new(
            party.Id,
            (PartyKind)party.Kind,
            party.FirstName,
            party.LastName,
            party.LegalName,
            party.DisplayName,
            contacts ? party.Mobile : null,
            contacts ? party.NationalCode : null,
            contacts ? party.Email : null,
            party.IsLinked,
            scope.OwnPartyIds.Contains(party.Id),
            scope.All && party.PendingPersonId is not null);
    }

    /// <summary>The records the scope shows: everyone, or the user's own records and the records of visible tenures.</summary>
    private IQueryable<BuildingParty> Visible(DataScope scope)
    {
        var parties = db.Parties.AsNoTracking();
        if (scope.All)
        {
            return parties;
        }

        var own = scope.OwnPartyIds.ToList();
        var tenures = db.Tenures.AsNoTracking().Where(scope.TenureFilter());
        return parties.Where(p => own.Contains(p.Id)
            || tenures.Any(t => t.ContactPartyId == p.Id || t.CoOwners.Any(c => c.PartyId == p.Id)));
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
