// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Contracts.Events;

/// <summary>A backup failed; operators are notified through this event (SEG-02 RN-6).</summary>
/// <param name="BackupId">The backup row that records the failure.</param>
/// <param name="Kind">The kind: <c>MANUAL</c>, <c>SCHEDULED</c> or <c>PRE_RESTORE</c>.</param>
/// <param name="Error">The reason.</param>
[IntegrationEventType("backup.failed")]
public sealed record BackupFailed(Guid BackupId, string Kind, string Error) : IIntegrationEvent;
