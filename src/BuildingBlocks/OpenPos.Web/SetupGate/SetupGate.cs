// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.AspNetCore.Http;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.Web.Problems;

namespace OpenPos.Web.SetupGate;

/// <summary>Tells whether the first-run setup wizard has been completed (CFG-01 RN-5). Implemented by the Organization module from F1.</summary>
public interface ISetupStatusProvider
{
    Task<bool> IsSetupCompletedAsync(CancellationToken cancellationToken);
}

/// <summary>While setup is pending, everything except the whitelisted prefixes answers <c>423 SETUP_REQUIRED</c>.</summary>
public sealed class SetupGateMiddleware(RequestDelegate next)
{
    private static readonly string[] ExemptPrefixes =
    [
        "/api/v1/setup",
        "/api/v1/auth",
        "/health",
        "/docs",
        "/api/v1/openapi.json",
    ];

    public static bool IsExempt(PathString path)
    {
        var value = path.Value ?? string.Empty;
        return ExemptPrefixes.Any(prefix =>
            value.Equals(prefix, StringComparison.OrdinalIgnoreCase)
            || (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && value.Length > prefix.Length && value[prefix.Length] == '/'));
    }

    public async Task InvokeAsync(HttpContext context, ISetupStatusProvider setup)
    {
        if (IsExempt(context.Request.Path) || await setup.IsSetupCompletedAsync(context.RequestAborted))
        {
            await next(context);
            return;
        }

        await ProblemResult.WriteAsync(context, Error.From(ErrorCodes.SetupRequired, detail: "Complete the initial setup (POST /api/v1/setup) before using the API"));
    }
}
