// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Web.Problems;

/// <summary>Builds RFC 9457 problem details with the stable <c>code</c>, field <c>errors[]</c>, <c>instance</c> and <c>request_id</c> (spec 0.1, Annex C).</summary>
public sealed class OpenPosProblemFactory(ErrorTitleProvider titles)
{
    public const string TypeBase = "https://openpos.dev/errors/";

    public static string TypeFor(string code) => TypeBase + code.Replace('_', '-').ToLowerInvariant();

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
            problem.Extensions["errors"] = error.Errors.Select(e => new { field = e.Field, code = e.Code, message = e.Message }).ToList();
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
