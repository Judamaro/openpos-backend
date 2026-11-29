// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>A month of the audit trail that was archived after the retention window (SEG-01 RN-5).</summary>
/// <param name="Id">The archive id.</param>
/// <param name="Partition">The partition that was archived.</param>
/// <param name="RangeFrom">Inclusive start.</param>
/// <param name="RangeTo">Exclusive end.</param>
/// <param name="RowCount">Entries in the archive.</param>
/// <param name="Sha256">SHA-256 of the compressed file.</param>
/// <param name="Signature">HMAC-SHA256 of the compressed file.</param>
/// <param name="CreatedAt">When the archive was made.</param>
public sealed record AuditArchiveDto(Guid Id, string Partition, DateTimeOffset RangeFrom, DateTimeOffset RangeTo, long RowCount, string Sha256, string Signature, DateTimeOffset CreatedAt);
