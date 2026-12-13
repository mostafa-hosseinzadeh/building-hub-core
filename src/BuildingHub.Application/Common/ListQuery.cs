using BuildingHub.Domain.Common;

namespace BuildingHub.Application.Common;

/// <summary>Validated list parameters (docs/api/README.md, API-05): <c>sort</c> from an allowed set, <c>dir</c>
/// <c>asc</c>, <c>desc</c> or <c>dsc</c>, <c>page</c> from 1 and <c>pageSize</c> up to 200 (default 50). Without a
/// sort the list is newest change first (DATA-02).</summary>
public sealed record ListQuery(string? Sort, bool Descending, int Page, int PageSize)
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 200;

    /// <summary>The sort name meaning newest change first, which is the default.</summary>
    public const string ChangedAt = "changedAt";

    public int Skip => (Page - 1) * PageSize;

    /// <summary>Parses the parameters; <paramref name="sorts"/> lists the allowed sort names besides
    /// <see cref="ChangedAt"/>.</summary>
    public static Result<ListQuery> Parse(string? sort, string? dir, int? page, int? pageSize, params string[] sorts)
    {
        ArgumentNullException.ThrowIfNull(sorts);
        var errors = new List<DomainError>();
        var pageNumber = page ?? 1;
        var size = pageSize ?? DefaultPageSize;
        if (pageNumber < 1)
        {
            errors.Add(new DomainError(Domain.Buildings.BuildingErrors.OutOfRange, "page"));
        }

        if (size is < 1 or > MaxPageSize)
        {
            errors.Add(new DomainError(Domain.Buildings.BuildingErrors.OutOfRange, "pageSize"));
        }

        var descending = dir?.ToUpperInvariant() switch
        {
            null => sort is null or ChangedAt,
            "DESC" or "DSC" => true,
            "ASC" => false,
            _ => (bool?)null,
        };
        if (descending is null)
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "dir"));
        }

        if (sort is not null && sort != ChangedAt && !sorts.Contains(sort, StringComparer.Ordinal))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "sort"));
        }

        return errors.Count > 0
            ? Result.Failure<ListQuery>(errors)
            : new ListQuery(sort ?? ChangedAt, descending!.Value, pageNumber, size);
    }
}
