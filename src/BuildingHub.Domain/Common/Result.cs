namespace BuildingHub.Domain.Common;

/// <summary>The outcome of an operation that can fail in expected ways: a value, or one or more errors.</summary>
public sealed class Result<T>
{
    private readonly T? _value;

    private Result(T value)
    {
        _value = value;
        Errors = [];
    }

    private Result(IReadOnlyList<DomainError> errors)
    {
        if (errors.Count == 0)
        {
            throw new ArgumentException("A failed result needs at least one error.", nameof(errors));
        }

        Errors = errors;
    }

    public bool IsSuccess => Errors.Count == 0;

    public IReadOnlyList<DomainError> Errors { get; }

    public T Value => IsSuccess ? _value! : throw new InvalidOperationException("The result has no value: " + Errors[0].Code);

    public static implicit operator Result<T>(T value) => new(value);

    public static implicit operator Result<T>(DomainError error) => new([error]);

    internal static Result<T> Create(T value) => new(value);

    internal static Result<T> Create(IReadOnlyList<DomainError> errors) => new(errors);
}

public static class Result
{
    public static Result<T> Success<T>(T value) => Result<T>.Create(value);

    public static Result<T> Failure<T>(DomainError error) => Result<T>.Create([error]);

    public static Result<T> Failure<T>(IReadOnlyList<DomainError> errors) => Result<T>.Create(errors);
}
