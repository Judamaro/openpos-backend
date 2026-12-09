// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.SetupGate;

/// <summary>While setup is pending, everything except the whitelisted prefixes answers <c>423 SETUP_REQUIRED</c>.</summary>
/// <param name="next">The next middleware in the pipeline.</param>
internal sealed class SetupGateMiddleware(RequestDelegate next)
{
    private static readonly string[] ExemptPrefixes =
    [
        "/api/v1/setup",
        "/api/v1/auth",
        "/health",
        "/api/v1/health",
        "/docs",
        "/api/v1/openapi.json",
        "/api/v1/system/version",
    ];

    /// <summary>Tells whether a path is reachable before setup is completed.</summary>
    /// <param name="path">The request path.</param>
    /// <returns><see langword="true"/> when the path matches a whitelisted prefix.</returns>
    public static bool IsExempt(PathString path)
    {
        var value = path.Value ?? string.Empty;
        return ExemptPrefixes.Any(prefix =>
            value.Equals(prefix, StringComparison.OrdinalIgnoreCase)
            || (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && value.Length > prefix.Length && value[prefix.Length] == '/'));
    }

    /// <summary>Lets the request through when setup is done or the path is exempt; otherwise answers <c>423 SETUP_REQUIRED</c>.</summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="setup">Reports whether setup is completed.</param>
    /// <returns>A task that completes when the request has been handled.</returns>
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
