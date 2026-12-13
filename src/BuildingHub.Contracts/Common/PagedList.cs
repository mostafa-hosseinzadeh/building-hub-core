namespace BuildingHub.Contracts.Common;

/// <summary>A page of a list (docs/api/README.md, Lists). <c>Page</c> counts from 1.</summary>
public sealed record PagedList<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);
