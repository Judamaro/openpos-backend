// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Api.Health;

/// <summary>Small JSON body for the health endpoints: <c>{ "status": "Healthy", "checks": { "database": "Healthy" } }</c>.</summary>
internal static class HealthResponseWriter
{
    /// <summary>Writes the health report as the small JSON body.</summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="report">The health report.</param>
    /// <returns>A task that completes when the body has been written.</returns>
    public static Task WriteAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";
        var body = new
        {
            status = report.Status.ToString(),
            checks = report.Entries.ToDictionary(entry => entry.Key, entry => entry.Value.Status.ToString()),
        };
        return context.Response.WriteAsync(JsonSerializer.Serialize(body), context.RequestAborted);
    }
}
