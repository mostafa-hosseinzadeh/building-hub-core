namespace BuildingHub.Contracts.Errors;

/// <summary>One entry of the <c>errors</c> array of a 400 problem: the field in camelCase JSON path form and a code.</summary>
public sealed record FieldError(string Field, string Code);
