// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.RateLimiting;

/// <summary>Shared counters of the fixed-window rate limiter: in memory for one process, or in the database so several replicas count together.</summary>
public interface IRateLimitStore
{
    /// <summary>Counts one request in the window of a partition.</summary>
    /// <param name="partition">The partition key (<c>key:&lt;id&gt;</c> or <c>ip:&lt;address&gt;</c>).</param>
    /// <param name="windowStart">The start of the one-minute window.</param>
    /// <param name="limit">Requests allowed per window; once a partition has reached it the store stops writing.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The number of requests of the partition in the window, including this one, or <c>limit + 1</c> when the partition was already exhausted.</returns>
    Task<int> IncrementAsync(string partition, DateTimeOffset windowStart, int limit, CancellationToken cancellationToken = default);
}
