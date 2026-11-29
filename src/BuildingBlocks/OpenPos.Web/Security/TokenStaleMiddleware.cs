// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Security;

/// <summary>Rejects requests whose access token is stale according to any registered <see cref="ITokenFreshnessCheck"/>.</summary>
/// <param name="next">The next middleware in the pipeline.</param>
internal sealed class TokenStaleMiddleware(RequestDelegate next)
{
    /// <summary>Answers <c>401 TOKEN_STALE</c> for stale tokens; otherwise runs the rest of the pipeline.</summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="checks">The registered freshness checks.</param>
    /// <returns>A task that completes when the request has been handled.</returns>
    public async Task InvokeAsync(HttpContext context, IEnumerable<ITokenFreshnessCheck> checks)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            foreach (var check in checks)
            {
                if (await check.IsStaleAsync(context.User, context.RequestAborted))
                {
                    await ProblemResult.WriteAsync(context, Error.From(ErrorCodes.TokenStale));
                    return;
                }
            }
        }

        await next(context);
    }
}
