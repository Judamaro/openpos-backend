// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Domain;

/// <summary>Wire names (UPPER_SNAKE) of the backup enums, as stored in the database and returned by the API.</summary>
public static class BackupWire
{
    /// <summary>Gets the wire name of a kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><c>MANUAL</c>, <c>SCHEDULED</c> or <c>PRE_RESTORE</c>.</returns>
    public static string Of(BackupKind kind) => kind switch
    {
        BackupKind.Manual => "MANUAL",
        BackupKind.Scheduled => "SCHEDULED",
        _ => "PRE_RESTORE",
    };

    /// <summary>Gets the wire name of a status.</summary>
    /// <param name="status">The status.</param>
    /// <returns><c>RUNNING</c>, <c>COMPLETED</c>, <c>FAILED</c> or <c>PRUNED</c>.</returns>
    public static string Of(BackupStatus status) => status switch
    {
        BackupStatus.Running => "RUNNING",
        BackupStatus.Completed => "COMPLETED",
        BackupStatus.Failed => "FAILED",
        _ => "PRUNED",
    };
}
