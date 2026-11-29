// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Contracts.Events;

/// <summary>The database and assets were replaced by the content of a backup (SEG-02 RN-5).</summary>
/// <param name="BackupFile">Name of the file that was restored.</param>
/// <param name="BackupCreatedAt">When the restored backup was taken.</param>
/// <param name="PreRestoreBackupId">The backup of the state that was replaced.</param>
/// <param name="RestoredBy">The administrator, or null when restored from the command line.</param>
/// <param name="MigrationsApplied">Whether pending migrations were applied afterwards (the backup came from an older version).</param>
[IntegrationEventType("system.restored")]
public sealed record SystemRestored(string BackupFile, DateTimeOffset BackupCreatedAt, Guid? PreRestoreBackupId, Guid? RestoredBy, bool MigrationsApplied) : IIntegrationEvent;
