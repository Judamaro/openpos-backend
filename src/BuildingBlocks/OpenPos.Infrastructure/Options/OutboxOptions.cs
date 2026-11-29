// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Options;

/// <summary>Tuning of the outbox dispatcher: batch size, polling and retry backoff.</summary>
public sealed class OutboxOptions
{
    /// <summary>Name of the configuration section that binds to these options.</summary>
    public const string Section = "Outbox";

    /// <summary>Gets or sets the maximum number of events delivered per processing pass.</summary>
    [Range(1, 1000)]
    public int BatchSize { get; set; } = 50;

    /// <summary>Gets or sets the number of delivery attempts after which an event is left for manual inspection.</summary>
    [Range(1, 100)]
    public int MaxAttempts { get; set; } = 10;

    /// <summary>Gets or sets how long the dispatcher sleeps when the outbox is empty.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Gets or sets the delay before the first retry; it doubles on every further attempt.</summary>
    public TimeSpan BaseRetryDelay { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Gets or sets the upper bound of the retry delay.</summary>
    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(5);
}
