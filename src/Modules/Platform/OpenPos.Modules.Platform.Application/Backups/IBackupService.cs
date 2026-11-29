// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Backups;

/// <summary>
/// Takes, verifies, prunes and restores backups (SEG-02). Backups and restores exclude each other through a PostgreSQL advisory lock
/// (<c>BACKUP_IN_PROGRESS</c>). Used by the API, the worker and the <c>pos</c> command line, so none of them depends on the others.
/// </summary>
public interface IBackupService
{
    /// <summary>Takes a backup: consistent dump, assets, manifest, ZIP, AES-256-GCM, checksum and read-back verification; then prunes by retention.</summary>
    /// <param name="kind">Why the backup is taken.</param>
    /// <param name="requestedBy">The administrator, or null for the scheduler.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The completed backup, or <c>BACKUP_IN_PROGRESS</c>, <c>BACKUP_NOT_CONFIGURED</c> or the failure (the row stays as FAILED and <c>backup.failed</c> is published).</returns>
    Task<Result<Backup>> CreateAsync(BackupKind kind, Guid? requestedBy, CancellationToken cancellationToken);

    /// <summary>Opens the file of a completed backup for download.</summary>
    /// <param name="backupId">The backup.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The file, or NOT_FOUND.</returns>
    Task<Result<BackupFile>> OpenAsync(Guid backupId, CancellationToken cancellationToken);

    /// <summary>Restores a registered backup (see <see cref="RestoreFileAsync"/> for the steps).</summary>
    /// <param name="backupId">The backup.</param>
    /// <param name="restoredBy">The administrator.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>What was restored, or the reason it was refused.</returns>
    Task<Result<RestoreResultDto>> RestoreAsync(Guid backupId, Guid? restoredBy, CancellationToken cancellationToken);

    /// <summary>
    /// Restores a backup file: refuses a backup that is newer than the code (<c>BACKUP_NEWER_THAN_CORE</c>), checks the checksum and the decryption
    /// (<c>BACKUP_CHECKSUM_MISMATCH</c>, <c>DECRYPTION_FAILED</c>), takes a pre-restore backup, enters maintenance mode, replaces every table in one
    /// transaction, writes the assets back, runs the migrations, leaves maintenance mode and publishes <c>system.restored</c>.
    /// </summary>
    /// <param name="path">The backup file.</param>
    /// <param name="keyBase64">The key of the file (base64, 32 bytes); null uses <c>Backups:EncryptionKey</c>.</param>
    /// <param name="restoredBy">The administrator, or null from the command line.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>What was restored, or the reason it was refused.</returns>
    Task<Result<RestoreResultDto>> RestoreFileAsync(string path, string? keyBase64, Guid? restoredBy, CancellationToken cancellationToken);
}
