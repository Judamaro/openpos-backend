// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Domain;

/// <summary>A backup of the installation (SEG-02): an encrypted ZIP with a logical dump of every table, the assets and a manifest.</summary>
public sealed class Backup
{
    /// <summary>Required by Entity Framework Core.</summary>
    private Backup()
    {
    }

    /// <summary>Gets the identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets why the backup was taken.</summary>
    public BackupKind Kind { get; private set; }

    /// <summary>Gets the state.</summary>
    public BackupStatus Status { get; private set; }

    /// <summary>Gets when the backup started.</summary>
    public DateTimeOffset StartedAt { get; private set; }

    /// <summary>Gets when the backup finished (successfully or not).</summary>
    public DateTimeOffset? FinishedAt { get; private set; }

    /// <summary>Gets the size of the encrypted file in bytes.</summary>
    public long? SizeBytes { get; private set; }

    /// <summary>Gets the SHA-256 of the encrypted file as lowercase hexadecimal.</summary>
    public string? Checksum { get; private set; }

    /// <summary>Gets the name of the backup file inside the destination folder.</summary>
    public string? FileName { get; private set; }

    /// <summary>Gets the version of the core that wrote the backup.</summary>
    public string? CoreVersion { get; private set; }

    /// <summary>Gets the applied migrations per schema as JSON.</summary>
    public string? SchemaVersion { get; private set; }

    /// <summary>Gets the destinations the file was written to, as JSON (the MVP has one local folder).</summary>
    public string? Destinations { get; private set; }

    /// <summary>Gets when the file was decrypted and its manifest read back successfully.</summary>
    public DateTimeOffset? VerifiedAt { get; private set; }

    /// <summary>Gets the failure message.</summary>
    public string? Error { get; private set; }

    /// <summary>Gets the user that asked for the backup, if any.</summary>
    public Guid? CreatedBy { get; private set; }

    /// <summary>Creates a running backup.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="kind">Why the backup is taken.</param>
    /// <param name="createdBy">The requester, if any.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>The backup.</returns>
    public static Backup Start(Guid id, BackupKind kind, Guid? createdBy, DateTimeOffset now) => new()
    {
        Id = id,
        Kind = kind,
        Status = BackupStatus.Running,
        StartedAt = now,
        CreatedBy = createdBy,
    };

    /// <summary>Marks the backup as completed and verified.</summary>
    /// <param name="fileName">The file name.</param>
    /// <param name="sizeBytes">The size of the encrypted file.</param>
    /// <param name="checksum">SHA-256 of the file.</param>
    /// <param name="coreVersion">Core version stored in the manifest.</param>
    /// <param name="schemaVersion">Applied migrations as JSON.</param>
    /// <param name="destinations">Destinations as JSON.</param>
    /// <param name="now">The current instant.</param>
    public void Complete(string fileName, long sizeBytes, string checksum, string coreVersion, string schemaVersion, string destinations, DateTimeOffset now)
    {
        Status = BackupStatus.Completed;
        FileName = fileName;
        SizeBytes = sizeBytes;
        Checksum = checksum;
        CoreVersion = coreVersion;
        SchemaVersion = schemaVersion;
        Destinations = destinations;
        FinishedAt = now;
        VerifiedAt = now;
        Error = null;
    }

    /// <summary>Marks the backup as failed.</summary>
    /// <param name="error">The reason.</param>
    /// <param name="now">The current instant.</param>
    public void Fail(string error, DateTimeOffset now)
    {
        Status = BackupStatus.Failed;
        Error = error.Length > 1900 ? error[..1900] : error;
        FinishedAt = now;
    }

    /// <summary>Marks the file as deleted by the retention policy.</summary>
    public void Prune() => Status = BackupStatus.Pruned;
}
