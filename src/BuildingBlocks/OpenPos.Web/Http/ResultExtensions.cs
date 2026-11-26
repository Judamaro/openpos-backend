// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.AspNetCore.Http;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;
using OpenPos.Web.Problems;

namespace OpenPos.Web.Http;

/// <summary>Maps application <see cref="Result"/>s to HTTP responses. Endpoints contain no logic beyond this call.</summary>
public static class ResultExtensions
{
    public static IResult ToHttpResult<T>(this Result<T> result, Func<T, IResult>? onSuccess = null) =>
        result.IsSuccess ? WithETag(onSuccess is null ? Results.Ok(result.Value) : onSuccess(result.Value), result.Value) : new ProblemResult(result.Error);

    public static IResult ToHttpResult(this Result result, Func<IResult>? onSuccess = null) =>
        result.IsSuccess ? (onSuccess?.Invoke() ?? Results.NoContent()) : new ProblemResult(result.Error);

    public static IResult ToCreatedResult<T>(this Result<T> result, Func<T, string> location) =>
        result.IsSuccess ? WithETag(Results.Created(location(result.Value), result.Value), result.Value) : new ProblemResult(result.Error);

    public static IResult ToProblem(this Error error) => new ProblemResult(error);

    private static IResult WithETag<T>(IResult inner, T value) =>
        value is IVersioned versioned ? new ETagResult(inner, versioned.Version) : inner;

    private sealed class ETagResult(IResult inner, int version) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers.ETag = ConditionalRequest.FormatETag(version);
            return inner.ExecuteAsync(httpContext);
        }
    }
}
