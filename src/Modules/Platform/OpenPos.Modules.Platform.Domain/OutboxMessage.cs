// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Domain;

/// <summary>Row of <c>platform.outbox</c>: an integration event waiting to be dispatched (spec 0.3).</summary>
public sealed class OutboxMessage
{
    /// <summary>Gets or sets the identifier of the event.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the type name of the integration event.</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Gets or sets the moment the event happened.</summary>
    public DateTimeOffset OccurredAt { get; set; }

    /// <summary>Gets or sets the branch the event belongs to, when it has one.</summary>
    public Guid? BranchId { get; set; }

    /// <summary>Gets or sets the user that caused the event, when there is one.</summary>
    public Guid? ActorId { get; set; }

    /// <summary>Gets or sets the JSON payload (jsonb).</summary>
    public string Payload { get; set; } = "{}";

    /// <summary>Gets or sets the schema version of the payload.</summary>
    public int SchemaVersion { get; set; } = 1;

    /// <summary>Gets or sets the moment the event was dispatched; null while it is pending.</summary>
    public DateTimeOffset? DispatchedAt { get; set; }

    /// <summary>Gets or sets the number of dispatch attempts made so far.</summary>
    public int Attempts { get; set; }

    /// <summary>Gets or sets the error of the last failed attempt.</summary>
    public string? LastError { get; set; }

    /// <summary>Gets or sets the moment of the next dispatch attempt.</summary>
    public DateTimeOffset? NextAttemptAt { get; set; }
}
