using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.People;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;
using DomainPartyKind = BuildingHub.Domain.People.PartyKind;
using PartyKind = BuildingHub.Contracts.People.PartyKind;

namespace BuildingHub.Application.People;

/// <summary>The people and companies a building pays for services (R-0027 FR-1 to FR-3): the building's records with at
/// least one service category. Nothing here looks outside the building.</summary>
public sealed class ServiceProviders(IAppDb db, AuditLog audit, PaymentDetails payments)
{
    public const string PartyCategoryIndex = "IX_PartyServiceCategory_PartyId_CategoryId";

    /// <summary>Lists providers, optionally of one category or whose name holds <paramref name="search"/> whatever its
    /// letter forms and spacing. <paramref name="sort"/> is <c>name</c> or <c>changedAt</c> (default, newest
    /// first).</summary>
    public async Task<Result<PagedList<ProviderSummary>>> ListAsync(
        string? search,
        long? categoryId,
        string? sort,
        string? dir,
        int? page,
        int? pageSize,
        CancellationToken cancellationToken)
    {
        var parsed = ListQuery.Parse(sort, dir, page, pageSize, "name");
        if (!parsed.IsSuccess)
        {
            return Result.Failure<PagedList<ProviderSummary>>(parsed.Errors);
        }

        if (search?.Trim().Length > Parties.SearchMaxLength)
        {
            return new DomainError(TextRules.TooLong, "search");
        }

        var list = parsed.Value;
        var query = db.Parties.AsNoTracking()
            .Where(p => db.PartyServiceCategories.Any(c => c.PartyId == p.Id && (categoryId == null || c.CategoryId == categoryId)));
        var key = PersianText.SearchKey(search);
        if (key.Length > 0)
        {
            query = query.Where(p => p.SearchName.Contains(key));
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
        var ids = parties.Select(p => p.Id).ToList();
        var categories = await CategoriesAsync(ids, cancellationToken);
        var defaults = await db.PaymentDetails.AsNoTracking()
            .Where(d => d.IsDefault && d.PartyId != null && ids.Contains(d.PartyId.Value))
            .ToDictionaryAsync(d => d.PartyId!.Value, cancellationToken);
        return new PagedList<ProviderSummary>(
            [.. parties.Select(p => new ProviderSummary(
                p.Id,
                (PartyKind)p.Kind,
                p.DisplayName,
                p.Phone ?? p.Mobile,
                [.. categories[p.Id]],
                defaults.TryGetValue(p.Id, out var detail) ? payments.DescribeDefault(detail) : null))],
            list.Page,
            list.PageSize,
            total);
    }

    public async Task<Result<ProviderDetails>> GetAsync(long id, CancellationToken cancellationToken)
    {
        var party = await db.Parties.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == id && db.PartyServiceCategories.Any(c => c.PartyId == p.Id), cancellationToken);
        return party is null ? PeopleResults.NotFound : await DescribeAsync(party, cancellationToken);
    }

    /// <summary>Records a new provider, or with <paramref name="id"/> changes one or makes another record of the
    /// building one, such as an owner who also repairs things (FR-2). A linked record keeps its name and mobile.</summary>
    public async Task<Result<SaveProviderResponse>> SaveAsync(long? id, SaveProviderRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Party is null)
        {
            return new DomainError(TextRules.Required, "party");
        }

        try
        {
            return await db.InTransactionAsync(token => SaveInTransactionAsync(id, input, token), cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new DomainError(ErrorCodes.Conflict);
        }
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, PartyCategoryIndex))
        {
            return new DomainError(ErrorCodes.Conflict);
        }
    }

    /// <summary>What a merge moves to the survivor (FR-3): the categories, contact people, expenses and payment details of the
    /// duplicate, and its phone and address where the survivor has none. The caller saves.</summary>
    internal async Task MoveAsync(BuildingParty duplicate, BuildingParty survivor, CancellationToken cancellationToken)
    {
        var categories = await db.PartyServiceCategories.Where(c => c.PartyId == duplicate.Id || c.PartyId == survivor.Id).ToListAsync(cancellationToken);
        var kept = categories.Where(c => c.PartyId == survivor.Id).Select(c => c.CategoryId).ToHashSet();
        foreach (var category in categories.Where(c => c.PartyId == duplicate.Id))
        {
            db.PartyServiceCategories.Remove(category);
            if (!kept.Contains(category.CategoryId))
            {
                db.PartyServiceCategories.Add(PartyServiceCategory.Of(survivor.Id, category.CategoryId));
            }
        }

        var contacts = await db.PartyContacts.Where(c => c.PartyId == duplicate.Id || c.PartyId == survivor.Id).ToListAsync(cancellationToken);
        var known = contacts.Where(c => c.PartyId == survivor.Id).ToList();
        foreach (var contact in contacts.Where(c => c.PartyId == duplicate.Id))
        {
            if (known.Exists(contact.HasSameData))
            {
                db.PartyContacts.Remove(contact);
            }
            else
            {
                contact.MoveToParty(survivor.Id);
            }
        }

        if (survivor.Kind == DomainPartyKind.Legal)
        {
            survivor.SetCompanyContact(survivor.Phone ?? duplicate.Phone, survivor.Address ?? duplicate.Address);
        }

        foreach (var expense in await db.Expenses.Where(e => e.ProviderId == duplicate.Id).ToListAsync(cancellationToken))
        {
            expense.MoveToProvider(survivor.Id);
        }

        await payments.MoveAsync(duplicate.Id, survivor.Id, cancellationToken);
    }

    private async Task<Result<SaveProviderResponse>> SaveInTransactionAsync(long? id, SaveProviderRequest input, CancellationToken cancellationToken)
    {
        var errors = new List<DomainError>();
        BuildingParty? party = null;
        Dictionary<string, string?> before = [];
        if (id is { } existing)
        {
            party = await db.Parties.SingleOrDefaultAsync(p => p.Id == existing, cancellationToken);
            if (party is null)
            {
                return PeopleResults.NotFound;
            }

            before = Parties.Fields(party);
            errors.AddRange(party.Change(Parties.ToDomain(input.Party)).Select(e => e.Under("party")));
        }
        else
        {
            var created = BuildingParty.Create(Parties.ToDomain(input.Party));
            errors.AddRange(created.Errors.Select(e => e.Under("party")));
            party = created.IsSuccess ? created.Value : null;
        }

        var contacts = Contacts(input, errors);
        var categoryIds = (input.CategoryIds ?? []).Distinct().ToList();
        if (categoryIds.Count == 0)
        {
            errors.Add(new DomainError(TextRules.Required, "categoryIds"));
        }
        else if (await db.ServiceCategories.CountAsync(c => categoryIds.Contains(c.Id), cancellationToken) != categoryIds.Count)
        {
            errors.Add(new DomainError(PeopleErrors.UnknownReference, "categoryIds"));
        }

        errors.AddRange(party?.SetCompanyContact(input.Phone, input.Address) ?? []);
        if (errors.Count > 0 || party is null)
        {
            return Result.Failure<SaveProviderResponse>(errors);
        }

        if (id is null)
        {
            db.Parties.Add(party);
        }

        await db.SaveAsync(cancellationToken);
        var after = Parties.Fields(party);
        var changed = after.Keys.Where(k => before.GetValueOrDefault(k) != after[k]).ToList();

        var categories = await db.PartyServiceCategories.Where(c => c.PartyId == party.Id).ToListAsync(cancellationToken);
        var had = categories.Select(c => c.CategoryId).ToHashSet();
        if (!had.SetEquals(categoryIds))
        {
            db.PartyServiceCategories.RemoveRange(categories.Where(c => !categoryIds.Contains(c.CategoryId)));
            db.PartyServiceCategories.AddRange(categoryIds.Where(c => !had.Contains(c)).Select(c => PartyServiceCategory.Of(party.Id, c)));
            changed.Add("categories");
        }

        var knownContacts = await db.PartyContacts.Where(c => c.PartyId == party.Id).OrderBy(c => c.Id).ToListAsync(cancellationToken);
        if (knownContacts.Count != contacts.Count || knownContacts.Zip(contacts).Any(c => !c.First.HasSameData(c.Second)))
        {
            db.PartyContacts.RemoveRange(knownContacts);
            contacts.ForEach(c => c.MoveToParty(party.Id));
            db.PartyContacts.AddRange(contacts);
            changed.Add("contacts");
        }

        if (changed.Count > 0)
        {
            // Personal data stays out of the audit trail: ids and the names of fields only.
            audit.Record(
                id is null ? "parties.provider_created" : "parties.provider_updated",
                nameof(BuildingParty),
                party.Id,
                new { party.Kind, Fields = changed, CategoryIds = categoryIds });
        }

        await db.SaveAsync(cancellationToken);
        var sameName = party.Kind == DomainPartyKind.Real
            ? []
            : await db.Parties.AsNoTracking()
                .Where(p => p.Kind == party.Kind && p.SearchName == party.SearchName && p.Id != party.Id)
                .OrderBy(p => p.Id)
                .Select(p => new PartyReference(p.Id, p.DisplayName))
                .ToListAsync(cancellationToken);
        return new SaveProviderResponse(
            await DescribeAsync(party, cancellationToken),
            await Parties.SameNationalCodeAsync(db, party, cancellationToken),
            sameName);
    }

    /// <summary>The contact people of the input; a person has none.</summary>
    private static List<PartyContact> Contacts(SaveProviderRequest input, List<DomainError> errors)
    {
        var contacts = new List<PartyContact>();
        var given = input.Contacts ?? [];
        if (given.Count > 0 && input.Party.Kind == PartyKind.Real)
        {
            errors.Add(new DomainError(PeopleErrors.NotApplicable, "contacts"));
        }
        else if (given.Count > PartyContact.MaxPerParty)
        {
            errors.Add(new DomainError(PeopleErrors.OutOfRange, "contacts"));
        }
        else
        {
            for (var i = 0; i < given.Count; i++)
            {
                var contact = PartyContact.Create(given[i]?.Name, given[i]?.Role, given[i]?.Phone);
                errors.AddRange(contact.Errors.Select(e => e.Under($"contacts[{i}]")));
                if (contact.IsSuccess)
                {
                    contacts.Add(contact.Value);
                }
            }
        }

        return contacts;
    }

    private async Task<ProviderDetails> DescribeAsync(BuildingParty party, CancellationToken cancellationToken)
    {
        var details = await db.PaymentDetails.AsNoTracking().Where(d => d.PartyId == party.Id).OrderBy(d => d.Id).ToListAsync(cancellationToken);
        var contacts = await db.PartyContacts.AsNoTracking().Where(c => c.PartyId == party.Id).OrderBy(c => c.Id)
            .Select(c => new ProviderContact(c.Name, c.Role, c.Phone))
            .ToListAsync(cancellationToken);
        return new ProviderDetails(
            Parties.Summarize(party, DataScope.Everything),
            party.Phone,
            party.Address,
            [.. (await CategoriesAsync([party.Id], cancellationToken))[party.Id]],
            contacts,
            await payments.DescribeAsync(details, cancellationToken));
    }

    private async Task<ILookup<long, ServiceCategoryItem>> CategoriesAsync(List<long> partyIds, CancellationToken cancellationToken)
    {
        var rows = await db.PartyServiceCategories.AsNoTracking().Where(p => partyIds.Contains(p.PartyId))
            .Join(db.ServiceCategories, p => p.CategoryId, c => c.Id, (p, c) => new { p.PartyId, c.Id, c.NameFa, c.NameEn })
            .OrderBy(r => r.Id)
            .ToListAsync(cancellationToken);
        return rows.ToLookup(r => r.PartyId, r => new ServiceCategoryItem(r.Id, r.NameFa, r.NameEn));
    }
}
