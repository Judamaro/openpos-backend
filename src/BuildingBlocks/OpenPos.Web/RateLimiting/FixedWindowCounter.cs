// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.RateLimiting;

/// <summary>
/// Fixed one-minute window limiter over an <see cref="IRateLimitStore"/>. Windows are aligned to the minute so the <c>RateLimit-Reset</c> header
/// is exact. If the store fails the request is allowed (fail-open) and a warning is logged: a broken counter must not take the API down.
/// </summary>
/// <param name="store">The shared counters.</param>
/// <param name="timeProvider">The time source.</param>
/// <param name="logger">The logger that reports store failures.</param>
public sealed class FixedWindowCounter(IRateLimitStore store, TimeProvider timeProvider, ILogger<FixedWindowCounter> logger)
{
    private const int WindowSeconds = 60;

    /// <summary>Counts one request and reports the state of the window.</summary>
    /// <param name="partition">The partition key.</param>
    /// <param name="limit">Requests allowed per window.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>Whether the request is allowed, how many requests remain and the seconds until the window resets.</returns>
    public async Task<RateLimitDecision> HitAsync(string partition, int limit, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var seconds = now.ToUnixTimeSeconds();
        var windowIndex = seconds / WindowSeconds;
        var resetSeconds = Math.Max((int)(((windowIndex + 1) * WindowSeconds) - seconds), 1);
        try
        {
            var count = await store.IncrementAsync(partition, DateTimeOffset.FromUnixTimeSeconds(windowIndex * WindowSeconds), limit, cancellationToken);
            return count > limit
                ? new RateLimitDecision(false, limit, 0, resetSeconds)
                : new RateLimitDecision(true, limit, limit - count, resetSeconds);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "The rate limit store failed; letting the request through");
            return new RateLimitDecision(true, limit, limit, resetSeconds);
        }
    }
}
