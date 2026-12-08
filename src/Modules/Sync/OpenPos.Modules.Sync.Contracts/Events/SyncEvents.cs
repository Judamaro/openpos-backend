// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Contracts.Events;

/// <summary>A batch of offline operations was processed (OFF-02 RN-13).</summary>
/// <param name="TerminalId">The terminal that sent the batch.</param>
/// <param name="BranchId">The branch of the terminal.</param>
/// <param name="Total">The operations of the batch.</param>
/// <param name="Applied">How many were applied without conflicts.</param>
/// <param name="Duplicate">How many were already processed.</param>
/// <param name="Conflict">How many were applied with a conflict.</param>
/// <param name="Rejected">How many were rejected.</param>
[IntegrationEventType("sync.batch_processed")]
public sealed record SyncBatchProcessed(Guid TerminalId, Guid BranchId, int Total, int Applied, int Duplicate, int Conflict, int Rejected) : IIntegrationEvent;

/// <summary>A batch carried operations older than 72 hours: the alert of OFF-01 RN-6 (OFF-02 RN-11).</summary>
/// <param name="TerminalId">The terminal that sent them.</param>
/// <param name="BranchId">The branch of the terminal.</param>
/// <param name="Count">How many operations were older than 72 hours.</param>
/// <param name="OldestClientCreatedAt">When the oldest one was created on the terminal.</param>
[IntegrationEventType("sync.stale_operations_received")]
public sealed record SyncStaleOperationsReceived(Guid TerminalId, Guid BranchId, int Count, DateTimeOffset OldestClientCreatedAt) : IIntegrationEvent;

/// <summary>An applied operation opened a conflict in the inbox (OFF-03 RN-5).</summary>
/// <param name="ConflictId">The conflict.</param>
/// <param name="OpId">The operation that produced it.</param>
/// <param name="Kind">The kind of conflict.</param>
/// <param name="EntityType">The type of entity it is about.</param>
/// <param name="EntityId">The entity it is about.</param>
/// <param name="TerminalId">The terminal that sent the operation.</param>
[IntegrationEventType("sync.conflict_detected")]
public sealed record SyncConflictDetected(Guid ConflictId, Guid OpId, string Kind, string EntityType, Guid EntityId, Guid TerminalId) : IIntegrationEvent;

/// <summary>A conflict of the inbox was resolved (OFF-03 RN-5).</summary>
/// <param name="ConflictId">The conflict.</param>
/// <param name="Kind">The kind of conflict.</param>
/// <param name="Resolution">The resolution chosen.</param>
/// <param name="EntityType">The type of entity it is about.</param>
/// <param name="EntityId">The entity it is about.</param>
/// <param name="MergeTargetId">The customer a merge went to, if any.</param>
/// <param name="ResolvedBy">Who resolved it.</param>
[IntegrationEventType("sync.conflict_resolved")]
public sealed record SyncConflictResolved(Guid ConflictId, string Kind, string Resolution, string EntityType, Guid EntityId, Guid? MergeTargetId, Guid? ResolvedBy) : IIntegrationEvent;
