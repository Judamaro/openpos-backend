// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Platform.Domain;

/// <summary>Row of <c>platform.outbox</c>: an integration event waiting to be dispatched (spec 0.3).</summary>
public sealed class OutboxMessage
{
    public Guid Id { get; set; }

    public string Type { get; set; } = string.Empty;

    public DateTimeOffset OccurredAt { get; set; }

    public Guid? BranchId { get; set; }

    public Guid? ActorId { get; set; }

    /// <summary>JSON payload (jsonb).</summary>
    public string Payload { get; set; } = "{}";

    public int SchemaVersion { get; set; } = 1;

    public DateTimeOffset? DispatchedAt { get; set; }

    public int Attempts { get; set; }

    public string? LastError { get; set; }

    public DateTimeOffset? NextAttemptAt { get; set; }
}

/// <summary>Row of <c>platform.inbox</c>: marks an event as processed by a consumer (idempotent consumption).</summary>
public sealed class InboxMessage
{
    public Guid EventId { get; set; }

    public string Handler { get; set; } = string.Empty;

    public DateTimeOffset ProcessedAt { get; set; }
}

/// <summary>Row of <c>platform.idempotency_keys</c>.</summary>
public sealed class IdempotencyKeyRecord
{
    public string Key { get; set; } = string.Empty;

    public string RequestHash { get; set; } = string.Empty;

    public int StatusCode { get; set; }

    public string ResponseBody { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Row of the hash-chained, month-partitioned <c>platform.audit_log</c> (spec SEG-01).</summary>
public sealed class AuditLogEntry
{
    public Guid Id { get; set; }

    public long Seq { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid? ActorId { get; set; }

    public Guid? AuthorizedBy { get; set; }

    public Guid? TerminalId { get; set; }

    public Guid? BranchId { get; set; }

    public string? Ip { get; set; }

    public string? UserAgent { get; set; }

    public string Action { get; set; } = string.Empty;

    public string? EntityType { get; set; }

    public string? EntityId { get; set; }

    public string? Before { get; set; }

    public string? After { get; set; }

    public string? RequestId { get; set; }

    public string PrevHash { get; set; } = string.Empty;

    public string Hash { get; set; } = string.Empty;
}

/// <summary>Row of <c>platform.system_state</c>: small key/value flags such as <c>setup_completed</c>.</summary>
public sealed class SystemStateEntry
{
    public string Key { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Row of <c>platform.assets</c>: registry of binary assets kept by the asset store.</summary>
public sealed class Asset
{
    public Guid Id { get; set; }

    public string ContentType { get; set; } = string.Empty;

    public long Size { get; set; }

    public string Sha256 { get; set; } = string.Empty;

    /// <summary>Path of the content relative to the store root.</summary>
    public string Path { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}
