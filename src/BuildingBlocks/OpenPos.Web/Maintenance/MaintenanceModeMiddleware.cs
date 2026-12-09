// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Maintenance;

/// <summary>While maintenance mode is on, everything except the health checks and the version endpoint answers <c>503 MAINTENANCE_MODE</c> with <c>Retry-After</c> (SEG-02 RN-5).</summary>
/// <param name="next">The next middleware in the pipeline.</param>
internal sealed class MaintenanceModeMiddleware(RequestDelegate next)
{
    private const int RetryAfterSeconds = 30;

    /// <summary>Lets the request through unless maintenance mode is on and the path is neither a health check (including <c>/api/v1/health</c>) nor the version endpoint.</summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="maintenance">Reports whether maintenance mode is on.</param>
    /// <returns>A task that completes when the request has been handled.</returns>
    public async Task InvokeAsync(HttpContext context, IMaintenanceModeProvider maintenance)
    {
        if (context.Request.Path.StartsWithSegments("/health") || context.Request.Path.StartsWithSegments("/api/v1/health") || context.Request.Path.StartsWithSegments("/api/v1/system/version") || !await maintenance.IsActiveAsync(context.RequestAborted))
        {
            await next(context);
            return;
        }

        await ProblemResult.WriteAsync(
            context,
            Error.From(ErrorCodes.MaintenanceMode, detail: "A restore is in progress; try again in a few minutes").WithRetryAfter(TimeSpan.FromSeconds(RetryAfterSeconds)));
    }
}
