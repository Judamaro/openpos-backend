// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Persistence.Rows;

/// <summary>A row of <c>webhook_delivery_attempts</c>: one try to send a delivery. Written with SQL by the delivery worker; mapped here for the migrations.</summary>
internal sealed class WebhookDeliveryAttemptRow
{
    /// <summary>Gets or sets the identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the delivery.</summary>
    public Guid DeliveryId { get; set; }

    /// <summary>Gets or sets the number of the attempt, from 1.</summary>
    public int Attempt { get; set; }

    /// <summary>Gets or sets the outcome: <c>SUCCEEDED</c> or <c>FAILED</c>.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>Gets or sets the instant the attempt started.</summary>
    public DateTimeOffset StartedAt { get; set; }

    /// <summary>Gets or sets the HTTP status of the response.</summary>
    public int? ResponseCode { get; set; }

    /// <summary>Gets or sets the milliseconds until the response or the failure.</summary>
    public int? ResponseMs { get; set; }

    /// <summary>Gets or sets the first 1024 bytes of the response.</summary>
    public string? ResponseExcerpt { get; set; }

    /// <summary>Gets or sets what went wrong.</summary>
    public string? Error { get; set; }
}
