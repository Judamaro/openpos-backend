// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Domain;

/// <summary>Row of <c>platform.inbox</c>: marks an event as processed by a consumer (idempotent consumption).</summary>
public sealed class InboxMessage
{
    /// <summary>Gets or sets the identifier of the processed event.</summary>
    public Guid EventId { get; set; }

    /// <summary>Gets or sets the name of the consumer that processed the event.</summary>
    public string Handler { get; set; } = string.Empty;

    /// <summary>Gets or sets the moment the event was processed.</summary>
    public DateTimeOffset ProcessedAt { get; set; }
}
