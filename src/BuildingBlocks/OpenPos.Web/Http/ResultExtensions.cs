// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Http;

/// <summary>Maps application <see cref="Result"/>s to HTTP responses. Endpoints contain no logic beyond this call.</summary>
public static class ResultExtensions
{
    /// <summary>Maps a <see cref="Result{T}"/> to <c>200 OK</c> (or a custom success result) with an <c>ETag</c> for versioned values, or to Problem Details.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="result">The application result.</param>
    /// <param name="onSuccess">Optional factory of the success response; defaults to <c>200 OK</c> with the value.</param>
    /// <returns>The HTTP result.</returns>
    public static IResult ToHttpResult<T>(this Result<T> result, Func<T, IResult>? onSuccess = null) =>
        result.IsSuccess ? WithETag(onSuccess is null ? Results.Ok(result.Value) : onSuccess(result.Value), result.Value) : new ProblemResult(result.Error);

    /// <summary>Maps a <see cref="Result"/> to <c>204 No Content</c> (or a custom success result), or to Problem Details.</summary>
    /// <param name="result">The application result.</param>
    /// <param name="onSuccess">Optional factory of the success response; defaults to <c>204 No Content</c>.</param>
    /// <returns>The HTTP result.</returns>
    public static IResult ToHttpResult(this Result result, Func<IResult>? onSuccess = null) =>
        result.IsSuccess ? (onSuccess?.Invoke() ?? Results.NoContent()) : new ProblemResult(result.Error);

    /// <summary>Maps a <see cref="Result{T}"/> to <c>201 Created</c> with a <c>Location</c> and an <c>ETag</c> for versioned values, or to Problem Details.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="result">The application result.</param>
    /// <param name="location">Builds the <c>Location</c> of the created resource from the value.</param>
    /// <returns>The HTTP result.</returns>
    public static IResult ToCreatedResult<T>(this Result<T> result, Func<T, string> location) =>
        result.IsSuccess ? WithETag(Results.Created(location(result.Value), result.Value), result.Value) : new ProblemResult(result.Error);

    /// <summary>Wraps an error as a Problem Details result.</summary>
    /// <param name="error">The error to render.</param>
    /// <returns>The HTTP result.</returns>
    public static IResult ToProblem(this Error error) => new ProblemResult(error);

    private static IResult WithETag<T>(IResult inner, T value) =>
        value is IVersioned versioned ? new ETagResult(inner, versioned.Version) : inner;

    private sealed class ETagResult(IResult inner, int version) : IResult
    {
        /// <inheritdoc />
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers.ETag = ConditionalRequest.FormatETag(version);
            return inner.ExecuteAsync(httpContext);
        }
    }
}
