// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Dashboard;

/// <summary>
/// In-memory cache of the dashboard, 60 seconds per entry (REP-03 RN-2), keyed by branch scope, period and permission set. Time comes from
/// <see cref="IClock"/> so tests can expire entries by moving the clock.
/// </summary>
/// <param name="clock">The clock.</param>
public sealed class DashboardCache(IClock clock)
{
    /// <summary>How long a computed dashboard is reused.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTimeOffset ExpiresAt, DashboardDto Value)> _entries = new();

    /// <summary>Returns the cached dashboard of the key, or computes and stores it.</summary>
    /// <param name="key">The key.</param>
    /// <param name="factory">Computes the dashboard.</param>
    /// <returns>The dashboard.</returns>
    public async Task<DashboardDto> GetOrCreateAsync(string key, Func<Task<DashboardDto>> factory)
    {
        var now = clock.UtcNow;
        if (_entries.TryGetValue(key, out var entry) && entry.ExpiresAt > now)
        {
            return entry.Value;
        }

        var value = await factory();
        _entries[key] = (clock.UtcNow.Add(Lifetime), value);
        if (_entries.Count > 512)
        {
            foreach (var stale in _entries.Where(pair => pair.Value.ExpiresAt <= now).Select(pair => pair.Key).ToList())
            {
                _entries.TryRemove(stale, out _);
            }
        }

        return value;
    }

    /// <summary>Drops every entry (used by tests and after bulk corrections of the facts).</summary>
    public void Clear() => _entries.Clear();
}
