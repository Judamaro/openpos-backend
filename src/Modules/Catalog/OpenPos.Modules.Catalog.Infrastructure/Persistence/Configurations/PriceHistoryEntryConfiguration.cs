// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Configurations;

/// <summary>Maps price history rows to the <c>catalog</c> schema.</summary>
internal sealed class PriceHistoryConfiguration : IEntityTypeConfiguration<PriceHistoryEntry>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<PriceHistoryEntry> builder)
    {
        builder.ToTable("price_history");
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.OldPrice).HasColumnType("numeric(19,4)");
        builder.Property(entry => entry.NewPrice).HasColumnType("numeric(19,4)");
        builder.Property(entry => entry.OldCost).HasColumnType("numeric(19,4)");
        builder.Property(entry => entry.NewCost).HasColumnType("numeric(19,4)");
        builder.Property(entry => entry.Reason).HasMaxLength(200);
        builder.HasIndex(entry => new { entry.VariantId, entry.ChangedAt });
        builder.HasOne<ProductVariant>().WithMany().HasForeignKey(entry => entry.VariantId).OnDelete(DeleteBehavior.Restrict);
    }
}
