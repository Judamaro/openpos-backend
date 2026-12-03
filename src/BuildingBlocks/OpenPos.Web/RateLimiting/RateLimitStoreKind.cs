// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.RateLimiting;

/// <summary>Where the rate limiter keeps its counters.</summary>
public enum RateLimitStoreKind
{
    /// <summary>The <c>platform.rate_limit_counters</c> table, shared by every replica of the API.</summary>
    Postgres,

    /// <summary>The memory of the process (a single replica).</summary>
    Memory,
}
