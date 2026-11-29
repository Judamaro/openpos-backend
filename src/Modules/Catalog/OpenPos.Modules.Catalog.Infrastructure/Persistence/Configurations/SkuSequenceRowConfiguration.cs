// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Configurations;

/// <summary>Maps the SKU counters to the <c>catalog</c> schema.</summary>
internal sealed class SkuSequenceConfiguration : IEntityTypeConfiguration<SkuSequenceRow>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SkuSequenceRow> builder)
    {
        builder.ToTable("sku_sequences");
        builder.HasKey(sequence => sequence.Prefix);
        builder.Property(sequence => sequence.Prefix).HasMaxLength(16);
    }
}
