// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.Results;

/// <summary>Outcome of an operation producing a <typeparamref name="T"/>.</summary>
/// <typeparam name="T">Type of the produced value.</typeparam>
public sealed class Result<T>
{
    private readonly T? _value;
    private readonly Error? _error;

    private Result(T? value, Error? error)
    {
        _value = value;
        _error = error;
    }

    /// <summary>Gets a value indicating whether the operation succeeded.</summary>
    public bool IsSuccess => _error is null;

    /// <summary>Gets a value indicating whether the operation failed.</summary>
    public bool IsFailure => _error is not null;

    /// <summary>Gets the produced value.</summary>
    /// <exception cref="InvalidOperationException">The result is a failure.</exception>
    public T Value => _error is null ? _value! : throw new InvalidOperationException("A failed result has no value.");

    /// <summary>Gets the failure error.</summary>
    /// <exception cref="InvalidOperationException">The result is successful.</exception>
    public Error Error => _error ?? throw new InvalidOperationException("A successful result has no error.");

    /// <summary>Creates a successful result.</summary>
    /// <param name="value">Produced value.</param>
    /// <returns>A successful result.</returns>
    public static Result<T> Success(T value) => new(value, null);

    /// <summary>Creates a failed result.</summary>
    /// <param name="error">Failure description.</param>
    /// <returns>A failed result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="error"/> is null.</exception>
    public static Result<T> Failure(Error error) => new(default, error ?? throw new ArgumentNullException(nameof(error)));

    /// <summary>Wraps a value in a successful result.</summary>
    /// <param name="value">Produced value.</param>
    public static implicit operator Result<T>(T value) => Success(value);

    /// <summary>Converts an error into a failed result.</summary>
    /// <param name="error">Failure description.</param>
    public static implicit operator Result<T>(Error error) => Failure(error);

    /// <summary>Transforms the value when successful, propagating the error otherwise.</summary>
    /// <typeparam name="TOut">Type of the mapped value.</typeparam>
    /// <param name="map">Value transformation.</param>
    /// <returns>The mapped result.</returns>
    public Result<TOut> Map<TOut>(Func<T, TOut> map) =>
        IsSuccess ? Result<TOut>.Success(map(Value)) : Result<TOut>.Failure(Error);

    /// <summary>Chains another fallible operation when successful, propagating the error otherwise.</summary>
    /// <typeparam name="TOut">Type of the chained value.</typeparam>
    /// <param name="bind">Operation applied to the value.</param>
    /// <returns>The chained result.</returns>
    public Result<TOut> Bind<TOut>(Func<T, Result<TOut>> bind) =>
        IsSuccess ? bind(Value) : Result<TOut>.Failure(Error);

    /// <summary>Projects the outcome to a single value.</summary>
    /// <typeparam name="TOut">Projected type.</typeparam>
    /// <param name="onSuccess">Projection applied on success.</param>
    /// <param name="onFailure">Projection applied on failure.</param>
    /// <returns>The projected value.</returns>
    public TOut Match<TOut>(Func<T, TOut> onSuccess, Func<Error, TOut> onFailure) =>
        IsSuccess ? onSuccess(Value) : onFailure(Error);

    /// <summary>Drops the value, keeping the outcome.</summary>
    /// <returns>The equivalent valueless result.</returns>
    public Result ToResult() => IsSuccess ? Result.Success() : Result.Failure(Error);
}
