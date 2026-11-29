// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Backups;

/// <summary>What a restore did (SEG-02 RN-5).</summary>
/// <param name="BackupFile">The file that was restored.</param>
/// <param name="BackupCreatedAt">When that backup was taken.</param>
/// <param name="PreRestoreBackupId">The backup of the state that was replaced.</param>
/// <param name="MigrationsApplied">Whether the backup came from an older version and the migrations ran afterwards.</param>
/// <param name="Tables">Tables reloaded.</param>
/// <param name="Rows">Rows loaded in total.</param>
/// <param name="AssetFiles">Asset files written back.</param>
/// <param name="RestoredAt">When the restore finished.</param>
public sealed record RestoreResultDto(string BackupFile, DateTimeOffset BackupCreatedAt, Guid? PreRestoreBackupId, bool MigrationsApplied, int Tables, long Rows, int AssetFiles, DateTimeOffset RestoredAt);
