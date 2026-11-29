// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Audit;

/// <summary>Options of the audit trail, bound from the <c>Audit</c> configuration section (SEG-01 RN-5).</summary>
internal sealed class AuditOptions
{
    /// <summary>Name of the configuration section.</summary>
    public const string Section = "Audit";

    /// <summary>Gets or sets how many years the audit trail stays in the database before a month is archived (5 by default).</summary>
    [Range(0, 100)]
    public int RetentionYears { get; set; } = 5;

    /// <summary>Gets or sets the key (at least 32 characters) that signs archives with HMAC-SHA256. Without it the archive job does nothing.</summary>
    public string? ArchiveSigningKey { get; set; }

    /// <summary>Gets the signing key as bytes, or null when it is missing or shorter than 32 characters.</summary>
    /// <returns>The key bytes.</returns>
    public byte[]? SigningKeyBytes() =>
        string.IsNullOrEmpty(ArchiveSigningKey) || ArchiveSigningKey.Length < 32 ? null : Encoding.UTF8.GetBytes(ArchiveSigningKey);
}
