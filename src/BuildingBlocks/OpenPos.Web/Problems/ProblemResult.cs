// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Problems;

/// <summary>Writes an <see cref="Error"/> as <c>application/problem+json</c>.</summary>
/// <param name="error">The error to write.</param>
public sealed class ProblemResult(Error error) : IResult
{
    /// <summary>Gets the error written by this result.</summary>
    public Error Error { get; } = error;

    /// <summary>Writes an error as Problem Details directly to the response.</summary>
    /// <param name="context">The HTTP context to write to.</param>
    /// <param name="error">The error to write.</param>
    /// <returns>A task that completes when the body has been written.</returns>
    public static Task WriteAsync(HttpContext context, Error error) => new ProblemResult(error).ExecuteAsync(context);

    /// <inheritdoc />
    public async Task ExecuteAsync(HttpContext httpContext)
    {
        var factory = httpContext.RequestServices.GetRequiredService<OpenPosProblemFactory>();
        var json = httpContext.RequestServices.GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions;
        var problem = factory.Create(httpContext, Error);

        var response = httpContext.Response;
        response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
        response.ContentType = "application/problem+json";
        response.Headers.ContentLanguage = httpContext.Items["openpos.problem_language"] as string ?? "es";
        if (response.StatusCode == StatusCodes.Status401Unauthorized)
        {
            response.Headers.WWWAuthenticate = "Bearer";
        }

        if (Error.Extensions?.TryGetValue(Error.RetryAfterSecondsKey, out var retryAfter) == true && retryAfter is int seconds)
        {
            response.Headers.RetryAfter = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        await JsonSerializer.SerializeAsync(response.Body, problem, json, httpContext.RequestAborted);
    }
}
