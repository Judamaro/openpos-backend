// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Http;

/// <summary>
/// Plumbing for API versioning (API-01 RN-4). An endpoint (or a group) that carries <see cref="DeprecatedEndpointMetadata"/> gets the
/// <c>Deprecation</c> header (RFC 9745) and, when a sunset date is known, the <c>Sunset</c> header (RFC 8594). Nothing in <c>/api/v1</c> is
/// deprecated: this is a documented no-op until an incompatible <c>/api/v2</c> exists.
/// </summary>
/// <param name="next">The next middleware in the pipeline.</param>
internal sealed class DeprecationMiddleware(RequestDelegate next)
{
    /// <summary>Adds the headers when the matched endpoint is deprecated and runs the rest of the pipeline.</summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>A task that completes when the request has been handled.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<DeprecatedEndpointMetadata>() is { } deprecated)
        {
            context.Response.OnStarting(() =>
            {
                context.Response.Headers["Deprecation"] = "@" + deprecated.Since.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
                if (deprecated.Sunset is { } sunset)
                {
                    context.Response.Headers["Sunset"] = sunset.ToString("R", CultureInfo.InvariantCulture);
                }

                return Task.CompletedTask;
            });
        }

        return next(context);
    }
}
