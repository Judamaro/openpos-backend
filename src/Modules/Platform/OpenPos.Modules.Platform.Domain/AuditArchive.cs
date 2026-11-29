// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Domain;

/// <summary>A month of the audit trail that left the retention window and was compressed, signed and stored as an asset (SEG-01 RN-5). The rows stay in the database.</summary>
public sealed class AuditArchive
{
    /// <summary>Required by Entity Framework Core.</summary>
    private AuditArchive()
    {
    }

    /// <summary>Gets the identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the name of the partition that was archived (<c>audit_log_2020_01</c>).</summary>
    public string Partition { get; private set; } = string.Empty;

    /// <summary>Gets the inclusive start of the archived range.</summary>
    public DateTimeOffset RangeFrom { get; private set; }

    /// <summary>Gets the exclusive end of the archived range.</summary>
    public DateTimeOffset RangeTo { get; private set; }

    /// <summary>Gets the number of entries in the archive.</summary>
    public long RowCount { get; private set; }

    /// <summary>Gets the asset that holds the gzip-compressed JSON lines.</summary>
    public Guid AssetId { get; private set; }

    /// <summary>Gets the SHA-256 of the compressed file as lowercase hexadecimal.</summary>
    public string Sha256 { get; private set; } = string.Empty;

    /// <summary>Gets the HMAC-SHA256 of the compressed file as lowercase hexadecimal.</summary>
    public string Signature { get; private set; } = string.Empty;

    /// <summary>Gets when the archive was made.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Creates an archive record.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="partition">The partition name.</param>
    /// <param name="rangeFrom">Inclusive start.</param>
    /// <param name="rangeTo">Exclusive end.</param>
    /// <param name="rowCount">Entries archived.</param>
    /// <param name="assetId">The asset with the file.</param>
    /// <param name="sha256">SHA-256 of the file.</param>
    /// <param name="signature">HMAC-SHA256 of the file.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>The archive.</returns>
    public static AuditArchive Create(Guid id, string partition, DateTimeOffset rangeFrom, DateTimeOffset rangeTo, long rowCount, Guid assetId, string sha256, string signature, DateTimeOffset now) => new()
    {
        Id = id,
        Partition = partition,
        RangeFrom = rangeFrom,
        RangeTo = rangeTo,
        RowCount = rowCount,
        AssetId = assetId,
        Sha256 = sha256,
        Signature = signature,
        CreatedAt = now,
    };
}
