// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.RateLimiting;

/// <summary>Limits of API-01 RN-3, bound from the <c>RateLimiting</c> configuration section.</summary>
public sealed class RateLimitOptions
{
    /// <summary>Name of the configuration section.</summary>
    public const string Section = "RateLimiting";

    /// <summary>Gets or sets the requests per minute and IP of the public endpoints (120 by default).</summary>
    public int PublicPerMinute { get; set; } = 120;

    /// <summary>Gets or sets the requests per minute of each API key (600 by default).</summary>
    public int ApiKeyPerMinute { get; set; } = 600;

    /// <summary>Gets or sets where the counters live: <see cref="RateLimitStoreKind.Postgres"/> (shared by all replicas, the default) or <see cref="RateLimitStoreKind.Memory"/>.</summary>
    public RateLimitStoreKind Store { get; set; } = RateLimitStoreKind.Postgres;
}
