// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="IdempotencyKeyRecord" /> to <c>platform.idempotency_keys</c>.</summary>
internal sealed class IdempotencyKeyConfiguration : IEntityTypeConfiguration<IdempotencyKeyRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<IdempotencyKeyRecord> builder)
    {
        builder.ToTable("idempotency_keys");
        builder.HasKey(record => record.Key);
        builder.Property(record => record.Key).HasMaxLength(100);
        builder.Property(record => record.RequestHash).IsRequired().HasMaxLength(64);
        builder.Property(record => record.ResponseBody).IsRequired();
        builder.HasIndex(record => record.CreatedAt).HasDatabaseName("ix_idempotency_keys_created_at");
    }
}
