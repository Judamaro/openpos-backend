// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Services;

/// <summary>Process-wide cache of effective permissions keyed by (user, branch, perm_version): a bump of the version is the invalidation.</summary>
internal sealed class PermissionCache : IDisposable
{
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = 10_000 });

    /// <summary>Looks a value up.</summary>
    /// <param name="key">The cache key.</param>
    /// <param name="value">The cached permissions when found.</param>
    /// <returns>True when the key is cached.</returns>
    public bool TryGet(string key, out EffectivePermissions? value) => _cache.TryGetValue(key, out value);

    /// <summary>Stores a value with a sliding expiration of 15 minutes.</summary>
    /// <param name="key">The cache key.</param>
    /// <param name="value">The permissions to cache.</param>
    public void Set(string key, EffectivePermissions value) =>
        _cache.Set(key, value, new MemoryCacheEntryOptions { Size = 1, SlidingExpiration = TimeSpan.FromMinutes(15) });

    /// <inheritdoc />
    public void Dispose() => _cache.Dispose();
}
