// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Domain;

/// <summary>A conflict an applied operation produced, for the inbox of OFF-03. The operation is applied; the conflict only asks for a decision.</summary>
public sealed class SyncConflict : AuditedRow
{
    /// <summary>The conflict is open.</summary>
    public const string Open = "OPEN";

    /// <summary>The conflict was resolved.</summary>
    public const string Resolved = "RESOLVED";

    /// <summary>Required by Entity Framework Core.</summary>
    private SyncConflict()
    {
    }

    /// <summary>Gets the conflict id.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the operation that produced it.</summary>
    public Guid OpId { get; private set; }

    /// <summary>Gets the kind, one of <see cref="SyncConflictKinds"/>.</summary>
    public string Kind { get; private set; } = string.Empty;

    /// <summary>Gets the type of the entity the conflict is about.</summary>
    public string EntityType { get; private set; } = string.Empty;

    /// <summary>Gets the entity the conflict is about.</summary>
    public Guid EntityId { get; private set; }

    /// <summary>Gets the terminal that sent the operation.</summary>
    public Guid TerminalId { get; private set; }

    /// <summary>Gets the user of the operation on the terminal, if known.</summary>
    public Guid? UserId { get; private set; }

    /// <summary>Gets what the client sent, as JSON.</summary>
    public string ClientVersion { get; private set; } = "{}";

    /// <summary>Gets what the server holds or computed, as JSON.</summary>
    public string ServerVersion { get; private set; } = "{}";

    /// <summary>Gets the status: <see cref="Open"/> or <see cref="Resolved"/>.</summary>
    public string Status { get; private set; } = Open;

    /// <summary>Gets the resolution chosen, once resolved.</summary>
    public string? Resolution { get; private set; }

    /// <summary>Gets the customer a merge resolved to.</summary>
    public Guid? MergeTargetId { get; private set; }

    /// <summary>Gets the note of the resolution.</summary>
    public string? Note { get; private set; }

    /// <summary>Gets who resolved it.</summary>
    public Guid? ResolvedBy { get; private set; }

    /// <summary>Gets when it was resolved.</summary>
    public DateTimeOffset? ResolvedAt { get; private set; }

    /// <summary>Opens a conflict.</summary>
    /// <param name="opId">The operation.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="entityType">The type of entity.</param>
    /// <param name="entityId">The entity.</param>
    /// <param name="terminalId">The terminal.</param>
    /// <param name="userId">The user of the operation.</param>
    /// <param name="clientVersion">What the client sent, as JSON.</param>
    /// <param name="serverVersion">What the server holds, as JSON.</param>
    /// <returns>The open conflict.</returns>
    public static SyncConflict Raise(Guid opId, string kind, string entityType, Guid entityId, Guid terminalId, Guid? userId, string clientVersion, string serverVersion) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            OpId = opId,
            Kind = kind,
            EntityType = entityType,
            EntityId = entityId,
            TerminalId = terminalId,
            UserId = userId,
            ClientVersion = clientVersion,
            ServerVersion = serverVersion,
            Status = Open,
        };
}

/// <summary>The kinds of conflict the application of an operation can open (OFF-03 RN-3).</summary>
public static class SyncConflictKinds
{
    /// <summary>The total of the sale does not match the recalculation.</summary>
    public const string TotalsMismatch = "TOTALS_MISMATCH";

    /// <summary>The customer of the sale does not exist.</summary>
    public const string CustomerMissing = "CUSTOMER_MISSING";

    /// <summary>The coupon went beyond its maximum uses.</summary>
    public const string CouponOveruse = "COUPON_OVERUSE";

    /// <summary>The customer shares the phone of an existing one.</summary>
    public const string CustomerDuplicate = "CUSTOMER_DUPLICATE";
}
