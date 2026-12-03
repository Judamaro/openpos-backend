// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.RateLimiting;

/// <summary>In-process counters keyed by partition and window. Windows older than the one being counted are dropped lazily; a partition stops counting at <c>limit + 1</c>.</summary>
public sealed class MemoryRateLimitStore : IRateLimitStore
{
    private readonly Dictionary<(string Partition, DateTimeOffset WindowStart), int> _windows = [];
    private readonly Lock _gate = new();
    private DateTimeOffset _lastSweep;

    /// <inheritdoc />
    public Task<int> IncrementAsync(string partition, DateTimeOffset windowStart, int limit, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Sweep(windowStart);
            var key = (partition, windowStart);
            _windows.TryGetValue(key, out var count);
            if (count <= limit)
            {
                count++;
                _windows[key] = count;
            }

            return Task.FromResult(count);
        }
    }

    private void Sweep(DateTimeOffset windowStart)
    {
        if (windowStart <= _lastSweep)
        {
            return;
        }

        _lastSweep = windowStart;
        foreach (var expired in _windows.Where(entry => entry.Key.WindowStart < windowStart).Select(entry => entry.Key).ToList())
        {
            _windows.Remove(expired);
        }
    }
}
