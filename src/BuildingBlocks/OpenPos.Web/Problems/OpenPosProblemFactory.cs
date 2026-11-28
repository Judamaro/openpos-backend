// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Problems;

/// <summary>Builds RFC 9457 problem details with the stable <c>code</c>, field <c>errors[]</c>, <c>instance</c> and <c>request_id</c> (spec 0.1, Annex C).</summary>
/// <param name="titles">Resolves localized titles.</param>
internal sealed class OpenPosProblemFactory(ErrorTitleProvider titles)
{
    /// <summary>Base URI of the problem <c>type</c> identifiers.</summary>
    public const string TypeBase = "https://openpos.dev/errors/";

    /// <summary>Builds the problem <c>type</c> URI of an error code (kebab-case).</summary>
    /// <param name="code">The stable error code.</param>
    /// <returns>The absolute type URI.</returns>
    public static string TypeFor(string code) => TypeBase + code.Replace('_', '-').ToLowerInvariant();

    /// <summary>Creates the problem details of an error for the current request.</summary>
    /// <param name="context">The HTTP context (language, path and trace identifier).</param>
    /// <param name="error">The error to describe.</param>
    /// <returns>The populated problem details.</returns>
    public ProblemDetails Create(HttpContext context, Error error)
    {
        var language = ErrorTitleProvider.ResolveLanguage(context.Request.Headers.AcceptLanguage.ToString());
        context.Items["openpos.problem_language"] = language;

        var problem = new ProblemDetails
        {
            Type = TypeFor(error.Code),
            Title = titles.GetTitle(error.Code, language),
            Status = ErrorTypeMapping.ToStatusCode(error.Type),
            Detail = error.Detail ?? (error.Message == error.Code ? null : error.Message),
            Instance = context.Request.Path.Value,
        };
        problem.Extensions["code"] = error.Code;
        if (error.Errors is { Count: > 0 })
        {
            problem.Extensions["errors"] = error.Errors.Select(fieldError => new { field = fieldError.Field, code = fieldError.Code, message = fieldError.Message }).ToList();
        }

        if (error.Extensions is { Count: > 0 })
        {
            foreach (var (key, value) in error.Extensions)
            {
                problem.Extensions[key] = value;
            }
        }

        problem.Extensions["request_id"] = context.TraceIdentifier;
        return problem;
    }
}
