namespace BuildingHub.Domain.Common;

/// <summary>An expected failure with a stable code (docs/api/README.md). <paramref name="Field"/> names the input that
/// caused it, in camelCase, when there is one.</summary>
public sealed record DomainError(string Code, string? Field = null)
{
    /// <summary>The same error for a field nested under <paramref name="prefix"/>, such as <c>building.name</c>.</summary>
    public DomainError Under(string prefix) => Field is null ? this : this with { Field = $"{prefix}.{Field}" };
}
