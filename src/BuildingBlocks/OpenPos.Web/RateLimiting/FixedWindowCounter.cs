// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.RateLimiting;

/// <summary>
/// Fixed one-minute window counters keyed by partition (an API key id or an IP address). Windows are aligned to the minute so the
/// <c>RateLimit-Reset</c> header is exact. Expired partitions are dropped lazily.
/// </summary>
/// <param name="timeProvider">The time source.</param>
public sealed class FixedWindowCounter(TimeProvider timeProvider)
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private readonly Dictionary<string, (long WindowIndex, int Count)> _windows = [];
    private readonly Lock _gate = new();
    private long _lastSweep;

    /// <summary>Counts one request and reports the state of the window.</summary>
    /// <param name="partition">The partition key.</param>
    /// <param name="limit">Requests allowed per window.</param>
    /// <returns>Whether the request is allowed, how many requests remain and the seconds until the window resets.</returns>
    public RateLimitDecision Hit(string partition, int limit)
    {
        var now = timeProvider.GetUtcNow();
        var windowIndex = now.ToUnixTimeSeconds() / (long)Window.TotalSeconds;
        var resetSeconds = (int)(((windowIndex + 1) * (long)Window.TotalSeconds) - now.ToUnixTimeSeconds());
        lock (_gate)
        {
            Sweep(windowIndex);
            var count = _windows.TryGetValue(partition, out var current) && current.WindowIndex == windowIndex ? current.Count : 0;
            if (count >= limit)
            {
                return new RateLimitDecision(false, limit, 0, Math.Max(resetSeconds, 1));
            }

            count++;
            _windows[partition] = (windowIndex, count);
            return new RateLimitDecision(true, limit, limit - count, Math.Max(resetSeconds, 1));
        }
    }

    private void Sweep(long windowIndex)
    {
        if (windowIndex == _lastSweep)
        {
            return;
        }

        _lastSweep = windowIndex;
        foreach (var expired in _windows.Where(entry => entry.Value.WindowIndex < windowIndex).Select(entry => entry.Key).ToList())
        {
            _windows.Remove(expired);
        }
    }
}
