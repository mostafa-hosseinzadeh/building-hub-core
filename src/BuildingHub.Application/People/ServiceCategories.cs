using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.People;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.People;

/// <summary>The kinds of service providers give (R-0027 FR-1): one list for all buildings, which the administrator adds
/// to.</summary>
public sealed class ServiceCategories(IAppDb db, AuditLog audit)
{
    public const string NameFaIndex = "IX_ServiceCategory_NameFa";
    public const string NameEnIndex = "IX_ServiceCategory_NameEn";

    /// <summary>The categories in the order they were added.</summary>
    public async Task<IReadOnlyList<ServiceCategoryItem>> ListAsync(CancellationToken cancellationToken) =>
        await db.ServiceCategories.AsNoTracking().OrderBy(c => c.Id)
            .Select(c => new ServiceCategoryItem(c.Id, c.NameFa, c.NameEn))
            .ToListAsync(cancellationToken);

    public async Task<Result<IReadOnlyList<ServiceCategoryItem>>> AddAsync(AddServiceCategoryRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var created = ServiceCategory.Create(input.NameFa, input.NameEn);
        if (!created.IsSuccess)
        {
            return Result.Failure<IReadOnlyList<ServiceCategoryItem>>(created.Errors);
        }

        var category = created.Value;
        var others = await ListAsync(cancellationToken);
        var taken = new List<DomainError>();
        if (others.Any(o => PersianText.SearchKey(o.NameFa) == PersianText.SearchKey(category.NameFa)))
        {
            taken.Add(new DomainError(PeopleErrors.CategoryNameTaken, "nameFa"));
        }

        if (others.Any(o => PersianText.SearchKey(o.NameEn) == PersianText.SearchKey(category.NameEn)))
        {
            taken.Add(new DomainError(PeopleErrors.CategoryNameTaken, "nameEn"));
        }

        if (taken.Count > 0)
        {
            return Result.Failure<IReadOnlyList<ServiceCategoryItem>>(taken);
        }

        try
        {
            return await db.InTransactionAsync(
                async token =>
                {
                    var added = ServiceCategory.Create(input.NameFa, input.NameEn).Value;
                    db.ServiceCategories.Add(added);
                    await db.SaveAsync(token);
                    audit.Record("platform.service_category_added", nameof(ServiceCategory), added.Id, new { added.NameFa, added.NameEn });
                    await db.SaveAsync(token);
                    return Result.Success(await ListAsync(token));
                },
                cancellationToken);
        }
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, NameFaIndex))
        {
            return new DomainError(PeopleErrors.CategoryNameTaken, "nameFa");
        }
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, NameEnIndex))
        {
            return new DomainError(PeopleErrors.CategoryNameTaken, "nameEn");
        }
    }
}
