// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.Results;

/// <summary>Outcome of an operation without a value.</summary>
public sealed class Result
{
    private static readonly Result Ok = new(null);
    private readonly Error? _error;

    private Result(Error? error) => _error = error;

    /// <summary>Gets a value indicating whether the operation succeeded.</summary>
    public bool IsSuccess => _error is null;

    /// <summary>Gets a value indicating whether the operation failed.</summary>
    public bool IsFailure => _error is not null;

    /// <summary>Gets the failure error.</summary>
    /// <exception cref="InvalidOperationException">The result is successful.</exception>
    public Error Error => _error ?? throw new InvalidOperationException("A successful result has no error.");

    /// <summary>Returns the shared successful result.</summary>
    /// <returns>A successful result.</returns>
    public static Result Success() => Ok;

    /// <summary>Creates a failed result.</summary>
    /// <param name="error">Failure description.</param>
    /// <returns>A failed result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="error"/> is null.</exception>
    public static Result Failure(Error error) => new(error ?? throw new ArgumentNullException(nameof(error)));

    /// <summary>Creates a successful result carrying a value.</summary>
    /// <typeparam name="T">Value type.</typeparam>
    /// <param name="value">Produced value.</param>
    /// <returns>A successful result.</returns>
    public static Result<T> Success<T>(T value) => Result<T>.Success(value);

    /// <summary>Creates a failed result for a value-producing operation.</summary>
    /// <typeparam name="T">Value type.</typeparam>
    /// <param name="error">Failure description.</param>
    /// <returns>A failed result.</returns>
    public static Result<T> Failure<T>(Error error) => Result<T>.Failure(error);

    /// <summary>Converts an error into a failed result.</summary>
    /// <param name="error">Failure description.</param>
    public static implicit operator Result(Error error) => Failure(error);

    /// <summary>Converts to a <see cref="Result{T}"/> of <see cref="Unit"/>, keeping the outcome.</summary>
    /// <returns>The equivalent unit result.</returns>
    public Result<Unit> ToUnitResult() => IsSuccess ? Result<Unit>.Success(Unit.Value) : Result<Unit>.Failure(Error);

    /// <summary>Projects the outcome to a single value.</summary>
    /// <typeparam name="TOut">Projected type.</typeparam>
    /// <param name="onSuccess">Projection applied on success.</param>
    /// <param name="onFailure">Projection applied on failure.</param>
    /// <returns>The projected value.</returns>
    public TOut Match<TOut>(Func<TOut> onSuccess, Func<Error, TOut> onFailure) =>
        IsSuccess ? onSuccess() : onFailure(Error);
}
