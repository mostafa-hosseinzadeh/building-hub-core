namespace BuildingHub.Contracts.Errors;

/// <summary>One entry of the <c>errors</c> array of a 400 problem: the field in camelCase JSON path form and a code.
/// <c>Apartments</c> are the numbers of the apartments it is about, when it is about some (R-0008 FR-13).</summary>
public sealed record FieldError(string Field, string Code, IReadOnlyList<string>? Apartments = null);
