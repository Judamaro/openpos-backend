// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Http;

/// <summary>Honors an incoming <c>X-Request-Id</c> (when it looks sane) or generates one, echoes it on the response and pushes it to the log context.</summary>
/// <param name="next">The next middleware in the pipeline.</param>
internal sealed class RequestIdMiddleware(RequestDelegate next)
{
    /// <summary>Name of the request id header.</summary>
    public const string HeaderName = "X-Request-Id";

    /// <summary>Assigns the request id, echoes it on the response and runs the rest of the pipeline.</summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>A task that completes when the request has been handled.</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[HeaderName].ToString();
        var requestId = IsAcceptable(incoming) ? incoming : Guid.CreateVersion7().ToString("N");

        context.TraceIdentifier = requestId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = requestId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty("RequestId", requestId))
        {
            await next(context);
        }
    }

    private static bool IsAcceptable(string value) =>
        value.Length is > 0 and <= 64 && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.');
}
