// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure;

/// <summary>What <c>pos restore</c> reports.</summary>
/// <param name="BackupFile">The file that was restored.</param>
/// <param name="PreRestoreBackupId">The backup of the state that was replaced.</param>
/// <param name="Tables">Tables reloaded.</param>
/// <param name="Rows">Rows loaded.</param>
/// <param name="AssetFiles">Asset files written back.</param>
public sealed record RestoreSummary(string BackupFile, Guid? PreRestoreBackupId, int Tables, long Rows, int AssetFiles);
