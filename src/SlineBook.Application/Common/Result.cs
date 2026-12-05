namespace SlineBook.Application.Common;

/// <summary>A failure with a stable code and a Vietnamese message ready for display.</summary>
public sealed record Error(string Code, string Message)
{
    public static Error Validation(string message) => new("validation", message);
}

/// <summary>Outcome of a use case. Expected failures are returned, not thrown.</summary>
public class Result
{
    protected Result(bool isSuccess, Error? error)
    {
        IsSuccess = isSuccess;
        Error = error;
    }

    public bool IsSuccess { get; }

    public bool IsFailure => !IsSuccess;

    public Error? Error { get; }

    public static Result Success() => new(true, null);

    public static Result Failure(Error error) => new(false, error);

    public static Result<T> Success<T>(T value) => new(value);

    public static Result<T> Failure<T>(Error error) => new(error);
}

public sealed class Result<T> : Result
{
    private readonly T? _value;

    internal Result(T value)
        : base(true, null) => _value = value;

    internal Result(Error error)
        : base(false, error)
    {
    }

    /// <summary>The value; throws when the result is a failure.</summary>
    public T Value => IsSuccess ? _value! : throw new InvalidOperationException($"Result is a failure: {Error!.Code}");

    public static implicit operator Result<T>(Error error) => new(error);
}
