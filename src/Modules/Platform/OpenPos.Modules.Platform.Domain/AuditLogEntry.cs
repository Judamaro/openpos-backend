// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Domain;

/// <summary>Row of the hash-chained, month-partitioned <c>platform.audit_log</c> (spec SEG-01).</summary>
public sealed class AuditLogEntry
{
    /// <summary>Gets or sets the identifier of the entry.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the position of the entry in the hash chain.</summary>
    public long Seq { get; set; }

    /// <summary>Gets or sets the moment the entry was written (the partition key).</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Gets or sets the user that performed the action.</summary>
    public Guid? ActorId { get; set; }

    /// <summary>Gets or sets the user that authorized the action through a supervisor override.</summary>
    public Guid? AuthorizedBy { get; set; }

    /// <summary>Gets or sets the terminal the action came from.</summary>
    public Guid? TerminalId { get; set; }

    /// <summary>Gets or sets the branch the action belongs to.</summary>
    public Guid? BranchId { get; set; }

    /// <summary>Gets or sets the IP address of the client.</summary>
    public string? Ip { get; set; }

    /// <summary>Gets or sets the user agent of the client.</summary>
    public string? UserAgent { get; set; }

    /// <summary>Gets or sets the code of the audited action.</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>Gets or sets the type of the affected entity.</summary>
    public string? EntityType { get; set; }

    /// <summary>Gets or sets the identifier of the affected entity.</summary>
    public string? EntityId { get; set; }

    /// <summary>Gets or sets the JSON state of the entity before the action.</summary>
    public string? Before { get; set; }

    /// <summary>Gets or sets the JSON state of the entity after the action.</summary>
    public string? After { get; set; }

    /// <summary>Gets or sets the identifier of the HTTP request that caused the action.</summary>
    public string? RequestId { get; set; }

    /// <summary>Gets or sets the hash of the previous entry of the chain.</summary>
    public string PrevHash { get; set; } = string.Empty;

    /// <summary>Gets or sets the hash of this entry, computed over its content and <see cref="PrevHash" />.</summary>
    public string Hash { get; set; } = string.Empty;
}
