// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="AuditArchive" /> to <c>platform.audit_archives</c>.</summary>
internal sealed class AuditArchiveConfiguration : IEntityTypeConfiguration<AuditArchive>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AuditArchive> builder)
    {
        builder.ToTable("audit_archives");
        builder.HasKey(archive => archive.Id);
        builder.Property(archive => archive.Id).ValueGeneratedNever();
        builder.Property(archive => archive.Partition).IsRequired().HasMaxLength(100);
        builder.Property(archive => archive.Sha256).IsRequired().HasMaxLength(64);
        builder.Property(archive => archive.Signature).IsRequired().HasMaxLength(64);
        builder.HasIndex(archive => archive.Partition).IsUnique();
        builder.HasIndex(archive => archive.RangeFrom);
    }
}
