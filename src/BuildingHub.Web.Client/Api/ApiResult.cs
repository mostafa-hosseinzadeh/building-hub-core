using BuildingHub.Contracts.Errors;

namespace BuildingHub.Web.Client.Api;

/// <summary>
/// A refused or failed call: the RFC 9457 problem the server sent (status, stable <c>code</c>, field errors and the
/// correlation ID), or a client-side failure with status 0 (<see cref="ClientCodes"/>).
/// </summary>
public sealed record ApiProblem(int Status, string Code, IReadOnlyList<FieldError> Errors, string? CorrelationId, string? Reason = null, IReadOnlyList<string>? Apartments = null)
{
    public static ApiProblem Client(string code) => new(0, code, [], null);

    /// <summary>The code of the field error for <paramref name="field"/> (camelCase JSON path), or null.</summary>
    public string? FieldCode(string field) =>
        Errors.FirstOrDefault(e => string.Equals(e.Field, field, StringComparison.OrdinalIgnoreCase))?.Code;

    /// <summary>The same problem as a form of one part of the request sees it: errors on <c>account.iban</c> are errors on
    /// <c>iban</c> within <c>account</c>.</summary>
    public ApiProblem Within(string part) => this with
    {
        Errors = [.. Errors.Select(e => e.Field.StartsWith(part + ".", StringComparison.OrdinalIgnoreCase) ? e with { Field = e.Field[(part.Length + 1)..] } : e)],
    };
}

/// <summary>Codes for failures that never reached a server answer. Not sent by the server.</summary>
public static class ClientCodes
{
    public const string Network = "client.network";
    public const string Timeout = "client.timeout";
    public const string InvalidResponse = "client.invalid_response";
}

/// <summary>The outcome of one API call: a value or a problem, never both (FE-14).</summary>
public sealed class ApiResult<T>
{
    internal ApiResult(T? value, ApiProblem? problem) => (Value, Problem) = (value, problem);

    public T? Value { get; }

    public ApiProblem? Problem { get; }

    public bool IsSuccess => Problem is null;
}

/// <summary>Creates <see cref="ApiResult{T}"/> values.</summary>
public static class ApiResult
{
    public static ApiResult<T> Success<T>(T value) => new(value, null);

    public static ApiResult<T> Failure<T>(ApiProblem problem) => new(default, problem);
}

/// <summary>The empty answer of a call that returns no body.</summary>
public readonly record struct NoContent;
