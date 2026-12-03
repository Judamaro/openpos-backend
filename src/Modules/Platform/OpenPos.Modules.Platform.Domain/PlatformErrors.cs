// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Domain;

/// <summary>Catalog of the errors of the Platform module (codes of Annex C).</summary>
public static class PlatformErrors
{
    /// <summary>Another backup or restore holds the advisory lock.</summary>
    /// <returns>The <c>BACKUP_IN_PROGRESS</c> error.</returns>
    public static Error BackupInProgress() => Error.From(ErrorCodes.BackupInProgress);

    /// <summary>The encryption key is missing or malformed.</summary>
    /// <returns>The <c>BACKUP_NOT_CONFIGURED</c> error.</returns>
    public static Error BackupNotConfigured() =>
        Error.From(ErrorCodes.BackupNotConfigured, detail: "Backups:EncryptionKey must be a base64 string of 32 bytes");

    /// <summary>The backup does not exist or its file is gone.</summary>
    /// <returns>A <c>NOT_FOUND</c> error.</returns>
    public static Error BackupNotFound() => Error.NotFound("Backup not found");

    /// <summary>The backup contains migrations the code does not know.</summary>
    /// <param name="schemas">The schemas that are ahead.</param>
    /// <returns>The <c>BACKUP_NEWER_THAN_CORE</c> error.</returns>
    public static Error BackupNewerThanCore(IEnumerable<string> schemas) =>
        Error.From(ErrorCodes.BackupNewerThanCore, detail: $"The backup was made by a newer version (schemas ahead: {string.Join(", ", schemas)})");

    /// <summary>The stored checksum of the file does not match its content.</summary>
    /// <returns>The <c>BACKUP_CHECKSUM_MISMATCH</c> error.</returns>
    public static Error ChecksumMismatch() => Error.From(ErrorCodes.BackupChecksumMismatch);

    /// <summary>The file could not be decrypted with the configured key.</summary>
    /// <returns>The <c>DECRYPTION_FAILED</c> error.</returns>
    public static Error DecryptionFailed() => Error.From(ErrorCodes.DecryptionFailed);

    /// <summary>The backup does not fit the current database structure.</summary>
    /// <param name="detail">What does not fit.</param>
    /// <returns>The <c>BACKUP_INCOMPATIBLE</c> error.</returns>
    public static Error BackupIncompatible(string detail) => Error.From(ErrorCodes.BackupIncompatible, detail: detail);

    /// <summary>The installation already holds data, so an export bundle cannot be imported into it.</summary>
    /// <param name="reasons">What makes the installation non-fresh.</param>
    /// <returns>The <c>IMPORT_TARGET_NOT_FRESH</c> error.</returns>
    public static Error ImportTargetNotFresh(IEnumerable<string> reasons) =>
        Error.From(ErrorCodes.ImportTargetNotFresh, detail: $"pos import-full only loads into a fresh installation, but {string.Join(", ", reasons)}");

    /// <summary>The confirmation phrase is wrong.</summary>
    /// <returns>A validation error on <c>confirmation</c>.</returns>
    public static Error ConfirmationRequired() => Error.Validation("confirmation", "must be the phrase RESTAURAR", "invalid_confirmation");

    /// <summary>The password of the administrator is wrong.</summary>
    /// <returns>The <c>INVALID_CREDENTIALS</c> error.</returns>
    public static Error InvalidPassword() => Error.From(ErrorCodes.InvalidCredentials);

    /// <summary>The system is in maintenance mode.</summary>
    /// <returns>The <c>MAINTENANCE_MODE</c> error.</returns>
    public static Error Maintenance() => Error.From(ErrorCodes.MaintenanceMode);

    /// <summary>The audit archive does not exist.</summary>
    /// <returns>A <c>NOT_FOUND</c> error.</returns>
    public static Error AuditArchiveNotFound() => Error.NotFound("Audit archive not found");
}
