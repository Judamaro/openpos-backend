// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Domain;

/// <summary>State of a backup (SEG-02).</summary>
public enum BackupStatus
{
    /// <summary>The dump is being written.</summary>
    Running,

    /// <summary>The backup file exists and was verified.</summary>
    Completed,

    /// <summary>The backup failed; <see cref="Backup.Error"/> holds the reason.</summary>
    Failed,

    /// <summary>The file was deleted by the retention policy; the row stays as evidence.</summary>
    Pruned,
}
