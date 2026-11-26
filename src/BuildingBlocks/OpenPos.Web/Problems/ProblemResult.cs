// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Web.Problems;

/// <summary>Writes an <see cref="Error"/> as <c>application/problem+json</c>.</summary>
public sealed class ProblemResult(Error error) : IResult
{
    public Error Error { get; } = error;

    public static Task WriteAsync(HttpContext context, Error error) => new ProblemResult(error).ExecuteAsync(context);

    public async Task ExecuteAsync(HttpContext httpContext)
    {
        var factory = httpContext.RequestServices.GetRequiredService<OpenPosProblemFactory>();
        var json = httpContext.RequestServices.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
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
