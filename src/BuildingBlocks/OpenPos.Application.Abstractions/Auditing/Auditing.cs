// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Application.Abstractions.Auditing;

/// <summary>An entry of the tamper-evident audit trail (spec SEG-01). Actor, terminal, IP and request id default from <c>ICurrentActor</c>.</summary>
/// <param name="Action">Name of the audited action.</param>
/// <param name="EntityType">Type of the affected entity, if any.</param>
/// <param name="EntityId">Identifier of the affected entity, if any.</param>
/// <param name="Before">State before the change, serialized into the entry.</param>
/// <param name="After">State after the change, serialized into the entry.</param>
/// <param name="AuthorizedBy">Supervisor that authorized the action through an override.</param>
/// <param name="ActorId">Actor override; defaults to the current actor.</param>
/// <param name="TerminalId">Terminal override; defaults to the current terminal.</param>
/// <param name="BranchId">Branch override; defaults to the current branch.</param>
public sealed record AuditEntry(
    string Action,
    string? EntityType = null,
    string? EntityId = null,
    object? Before = null,
    object? After = null,
    Guid? AuthorizedBy = null,
    Guid? ActorId = null,
    Guid? TerminalId = null,
    Guid? BranchId = null);

/// <summary>Writes entries to the tamper-evident audit trail.</summary>
public interface IAuditLog
{
    /// <summary>Appends an entry inside the current transaction (or its own when none is active), chaining its hash.</summary>
    /// <param name="entry">Entry to record.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the entry has been written.</returns>
    Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken = default);
}

/// <summary>Result of walking the hash chain.</summary>
/// <param name="Valid">Whether the whole range is intact.</param>
/// <param name="FirstBrokenId">Identifier of the first entry whose hash does not match, if any.</param>
/// <param name="FirstBrokenSeq">Sequence number of the first broken entry, if any.</param>
/// <param name="EntriesChecked">Number of entries walked.</param>
public sealed record AuditChainVerification(bool Valid, Guid? FirstBrokenId, long? FirstBrokenSeq, long EntriesChecked);

/// <summary>Verifies the integrity of the audit hash chain.</summary>
public interface IAuditChainVerifier
{
    /// <summary>Recomputes the hashes of the entries in a time range and compares them with the stored ones.</summary>
    /// <param name="from">Inclusive lower bound, or null for the start of the trail.</param>
    /// <param name="to">Inclusive upper bound, or null for the end of the trail.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The verification outcome.</returns>
    Task<AuditChainVerification> VerifyAsync(DateTimeOffset? from = null, DateTimeOffset? to = null, CancellationToken cancellationToken = default);
}

/// <summary>Declares that executing a command is audited under the given permission/action. Used by architecture rules for sensitive permissions.</summary>
/// <param name="permission">Permission under which the command is audited.</param>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class AuditedAttribute(string permission) : Attribute
{
    /// <summary>Gets the permission under which the command is audited.</summary>
    public string Permission { get; } = permission;
}

/// <summary>Commands implementing this are audited by the application layer with the returned entry.</summary>
public interface IAuditableCommand
{
    /// <summary>Gets the name of the action recorded in the audit entry.</summary>
    string AuditAction { get; }
}
