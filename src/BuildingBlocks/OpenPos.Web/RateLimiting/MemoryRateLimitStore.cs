// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.RateLimiting;

/// <summary>In-process counters. Partitions of windows older than the one being counted are dropped lazily.</summary>
public sealed class MemoryRateLimitStore : IRateLimitStore
{
    private readonly Dictionary<string, (DateTimeOffset WindowStart, int Count)> _windows = [];
    private readonly Lock _gate = new();
    private DateTimeOffset _lastSweep;

    /// <inheritdoc />
    public Task<int> IncrementAsync(string partition, DateTimeOffset windowStart, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Sweep(windowStart);
            var count = _windows.TryGetValue(partition, out var current) && current.WindowStart == windowStart ? current.Count : 0;
            count++;
            _windows[partition] = (windowStart, count);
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
        foreach (var expired in _windows.Where(entry => entry.Value.WindowStart < windowStart).Select(entry => entry.Key).ToList())
        {
            _windows.Remove(expired);
        }
    }
}
