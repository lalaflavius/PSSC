namespace EventRent.BuildingBlocks.Results;

public sealed class Result<TValue, TError>
{
    private readonly TValue? _value;
    private readonly TError? _error;

    private Result(bool isSuccess, TValue? value, TError? error)
    {
        IsSuccess = isSuccess;
        _value = value;
        _error = error;
    }

    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public TValue Value => IsSuccess ? _value! : throw new InvalidOperationException("A failure result has no value.");
    public TError Error => IsFailure ? _error! : throw new InvalidOperationException("A success result has no error.");

    public static Result<TValue, TError> Success(TValue value) => new(true, value, default);
    public static Result<TValue, TError> Failure(TError error) => new(false, default, error);

    public TResult Match<TResult>(Func<TValue, TResult> success, Func<TError, TResult> failure) =>
        IsSuccess ? success(Value) : failure(Error);

    public Result<TNext, TError> Map<TNext>(Func<TValue, TNext> map) =>
        IsSuccess ? Result<TNext, TError>.Success(map(Value)) : Result<TNext, TError>.Failure(Error);

    public Result<TNext, TError> Bind<TNext>(Func<TValue, Result<TNext, TError>> bind) =>
        IsSuccess ? bind(Value) : Result<TNext, TError>.Failure(Error);

    public Result<TValue, TNextError> MapError<TNextError>(Func<TError, TNextError> map) =>
        IsSuccess ? Result<TValue, TNextError>.Success(Value) : Result<TValue, TNextError>.Failure(map(Error));
}

public static class Result
{
    public static Result<TValue, TError> Success<TValue, TError>(TValue value) => Result<TValue, TError>.Success(value);
    public static Result<TValue, TError> Failure<TValue, TError>(TError error) => Result<TValue, TError>.Failure(error);
}
