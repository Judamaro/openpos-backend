// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Backups;

/// <summary>Read and settings side of <c>platform.backups</c> and <c>platform.backup_settings</c>.</summary>
public interface IBackupRepository
{
    /// <summary>Lists backups with keyset pagination, newest first by default, without the pruned ones.</summary>
    /// <param name="sort">The sort (<c>started_at</c>; <c>-</c> for descending), or null for newest first.</param>
    /// <param name="cursor">The cursor of the previous page, or null.</param>
    /// <param name="limit">The page size.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The page, or <c>VALIDATION_FAILED</c> for an invalid <c>sort</c> or <c>cursor</c>.</returns>
    Task<Result<CursorPage<Backup>>> ListAsync(string? sort, string? cursor, int limit, CancellationToken cancellationToken);

    /// <summary>Finds a backup.</summary>
    /// <param name="id">The backup.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The backup, or null.</returns>
    Task<Backup?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Reads the settings, creating the default row when it does not exist.</summary>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The settings.</returns>
    Task<BackupSettings> GetSettingsAsync(CancellationToken cancellationToken);

    /// <summary>Saves the changes made to the settings returned by <see cref="GetSettingsAsync"/>.</summary>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>A task that completes when the settings are saved.</returns>
    Task SaveSettingsAsync(CancellationToken cancellationToken);
}
