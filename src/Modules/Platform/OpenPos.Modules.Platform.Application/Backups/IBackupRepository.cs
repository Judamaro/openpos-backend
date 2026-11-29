// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Backups;

/// <summary>Read and settings side of <c>platform.backups</c> and <c>platform.backup_settings</c>.</summary>
public interface IBackupRepository
{
    /// <summary>Lists backups newest first, without the pruned ones.</summary>
    /// <param name="before">Keyset position of the previous page, or null.</param>
    /// <param name="limit">Maximum number of rows to return.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The backups.</returns>
    Task<IReadOnlyList<Backup>> ListAsync((DateTimeOffset StartedAt, Guid Id)? before, int limit, CancellationToken cancellationToken);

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
