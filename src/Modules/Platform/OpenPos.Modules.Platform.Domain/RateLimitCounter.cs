// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Domain;

/// <summary>Row of <c>platform.rate_limit_counters</c>: requests counted for a partition in a one-minute window, shared by every API replica.</summary>
public sealed class RateLimitCounter
{
    /// <summary>Gets or sets the partition key (<c>key:&lt;api key id&gt;</c> or <c>ip:&lt;address&gt;</c>).</summary>
    public string Partition { get; set; } = string.Empty;

    /// <summary>Gets or sets the start of the window.</summary>
    public DateTimeOffset WindowStart { get; set; }

    /// <summary>Gets or sets the number of requests counted in the window.</summary>
    public int Count { get; set; }
}
