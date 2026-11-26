// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Application.Abstractions.Auditing;

/// <summary>An entry of the tamper-evident audit trail (spec SEG-01). Actor, terminal, IP and request id default from <c>ICurrentActor</c>.</summary>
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

public interface IAuditLog
{
    /// <summary>Appends an entry inside the current transaction (or its own when none is active), chaining its hash.</summary>
    Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken = default);
}

/// <summary>Result of walking the hash chain.</summary>
public sealed record AuditChainVerification(bool Valid, Guid? FirstBrokenId, long? FirstBrokenSeq, long EntriesChecked);

public interface IAuditChainVerifier
{
    Task<AuditChainVerification> VerifyAsync(DateTimeOffset? from = null, DateTimeOffset? to = null, CancellationToken cancellationToken = default);
}

/// <summary>Declares that executing a command is audited under the given permission/action. Used by architecture rules for sensitive permissions.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class AuditedAttribute(string permission) : Attribute
{
    public string Permission { get; } = permission;
}

/// <summary>Commands implementing this are audited by the application layer with the returned entry.</summary>
public interface IAuditableCommand
{
    string AuditAction { get; }
}
