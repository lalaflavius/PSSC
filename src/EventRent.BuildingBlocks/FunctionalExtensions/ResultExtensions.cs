using EventRent.BuildingBlocks.Results;

namespace EventRent.BuildingBlocks.FunctionalExtensions;

public static class ResultExtensions
{
    public static Result<TOut, TError> Bind<TIn, TOut, TError>(
        this Result<TIn, TError> result,
        Func<TIn, Result<TOut, TError>> bind) => result.Bind(bind);

    public static Result<TValue, TNextError> MapError<TValue, TError, TNextError>(
        this Result<TValue, TError> result,
        Func<TError, TNextError> map) => result.MapError(map);
}
