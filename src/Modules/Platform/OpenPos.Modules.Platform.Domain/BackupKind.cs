// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Domain;

/// <summary>Why a backup was taken (SEG-02).</summary>
public enum BackupKind
{
    /// <summary>Requested by an administrator (<c>POST /backups</c> or <c>pos backup</c>).</summary>
    Manual,

    /// <summary>Taken by the daily scheduled job.</summary>
    Scheduled,

    /// <summary>Safety copy of the current state taken right before a restore.</summary>
    PreRestore,
}
