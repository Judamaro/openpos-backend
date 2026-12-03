// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.RateLimiting;

/// <summary>
/// API-01 RN-3: 600 requests per minute for each API key (partitioned by key id) and 120 per minute and IP for the public endpoints. Limited
/// responses carry <c>RateLimit-Limit</c>, <c>RateLimit-Remaining</c> and <c>RateLimit-Reset</c> (seconds); a rejection is <c>429 RATE_LIMITED</c>
/// with <c>Retry-After</c>. Runs after authentication, so the API key claims are known.
/// </summary>
/// <param name="next">The next middleware in the pipeline.</param>
internal sealed class RateLimitMiddleware(RequestDelegate next)
{
    /// <summary>Name of the claim that carries the API key id (set by the Identity module's handler).</summary>
    public const string ApiKeyIdClaim = OpenPosClaims.ApiKeyId;

    /// <summary>Counts the request against its partition (if any) and either lets it through or answers 429.</summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="counter">The window counters.</param>
    /// <param name="options">The configured limits.</param>
    /// <returns>A task that completes when the request has been handled.</returns>
    public async Task InvokeAsync(HttpContext context, FixedWindowCounter counter, IOptions<RateLimitOptions> options)
    {
        var (partition, limit) = Resolve(context, options.Value);
        if (partition is null)
        {
            await next(context);
            return;
        }

        var decision = await counter.HitAsync(partition, limit, context.RequestAborted);
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers["RateLimit-Limit"] = decision.Limit.ToString(CultureInfo.InvariantCulture);
            headers["RateLimit-Remaining"] = decision.Remaining.ToString(CultureInfo.InvariantCulture);
            headers["RateLimit-Reset"] = decision.ResetSeconds.ToString(CultureInfo.InvariantCulture);
            return Task.CompletedTask;
        });
        if (decision.Allowed)
        {
            await next(context);
            return;
        }

        await ProblemResult.WriteAsync(context, Error.From(ErrorCodes.RateLimited).WithRetryAfter(TimeSpan.FromSeconds(decision.ResetSeconds)));
    }

    private static (string? Partition, int Limit) Resolve(HttpContext context, RateLimitOptions options)
    {
        var endpoint = context.GetEndpoint();
        var isPublic = endpoint?.Metadata.GetOrderedMetadata<EnableRateLimitingAttribute>().Any(attribute => attribute.PolicyName == RateLimitPolicies.Public) == true;
        if (isPublic)
        {
            return ("ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"), options.PublicPerMinute);
        }

        var keyId = context.User.FindFirst(ApiKeyIdClaim)?.Value;
        return keyId is null ? (null, 0) : ("key:" + keyId, options.ApiKeyPerMinute);
    }
}
