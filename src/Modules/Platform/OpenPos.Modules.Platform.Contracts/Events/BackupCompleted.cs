// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Contracts.Events;

/// <summary>A backup finished, was decrypted again and its manifest read back successfully (SEG-02).</summary>
/// <param name="BackupId">The backup.</param>
/// <param name="Kind">The kind: <c>MANUAL</c>, <c>SCHEDULED</c> or <c>PRE_RESTORE</c>.</param>
/// <param name="SizeBytes">Size of the encrypted file.</param>
/// <param name="Checksum">SHA-256 of the file.</param>
/// <param name="CoreVersion">Version of the core that wrote the backup.</param>
[IntegrationEventType("backup.completed")]
public sealed record BackupCompleted(Guid BackupId, string Kind, long SizeBytes, string Checksum, string CoreVersion) : IIntegrationEvent;
