// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Backups;

/// <summary>A backup as returned by the API (SEG-02). The location of the file on disk is not exposed.</summary>
/// <param name="Id">The backup id.</param>
/// <param name="Kind">MANUAL, SCHEDULED or PRE_RESTORE.</param>
/// <param name="Status">RUNNING, COMPLETED, FAILED or PRUNED.</param>
/// <param name="StartedAt">When it started.</param>
/// <param name="FinishedAt">When it finished.</param>
/// <param name="SizeBytes">Size of the encrypted file.</param>
/// <param name="Checksum">SHA-256 of the encrypted file.</param>
/// <param name="FileName">The file name offered on download.</param>
/// <param name="CoreVersion">Version of the core that wrote it.</param>
/// <param name="SchemaVersion">Applied migrations per schema.</param>
/// <param name="Destinations">Where the file was written.</param>
/// <param name="VerifiedAt">When it was decrypted and read back successfully.</param>
/// <param name="Error">The failure message.</param>
/// <param name="CreatedBy">The administrator that asked for it.</param>
public sealed record BackupDto(
    Guid Id,
    string Kind,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    long? SizeBytes,
    string? Checksum,
    string? FileName,
    string? CoreVersion,
    JsonNode? SchemaVersion,
    JsonNode? Destinations,
    DateTimeOffset? VerifiedAt,
    string? Error,
    Guid? CreatedBy)
{
    /// <summary>Maps a backup.</summary>
    /// <param name="backup">The backup.</param>
    /// <returns>The DTO.</returns>
    public static BackupDto From(Backup backup) => new(
        backup.Id,
        BackupWire.Of(backup.Kind),
        BackupWire.Of(backup.Status),
        backup.StartedAt,
        backup.FinishedAt,
        backup.SizeBytes,
        backup.Checksum,
        backup.FileName,
        backup.CoreVersion,
        backup.SchemaVersion is null ? null : JsonNode.Parse(backup.SchemaVersion),
        backup.Destinations is null ? null : JsonNode.Parse(backup.Destinations),
        backup.VerifiedAt,
        backup.Error,
        backup.CreatedBy);
}
