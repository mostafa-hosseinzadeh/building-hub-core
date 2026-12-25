namespace BuildingHub.Domain.Common;

/// <summary>An expected failure with a stable code (docs/api/README.md). <paramref name="Field"/> names the input that
/// caused it, in camelCase, when there is one.</summary>
public sealed record DomainError(string Code, string? Field = null)
{
    /// <summary>The numbers of the apartments the error is about, when a refusal has to name them (R-0008 FR-13).</summary>
    public IReadOnlyList<string>? Apartments { get; init; }

    /// <summary>By how many rials two amounts that must be equal differ, when a refusal has to state it (R-0032 AC-2).</summary>
    public long? Difference { get; init; }

    /// <summary>The same error for a field nested under <paramref name="prefix"/>, such as <c>building.name</c>.</summary>
    public DomainError Under(string prefix) => Field is null ? this : this with { Field = $"{prefix}.{Field}" };
}
