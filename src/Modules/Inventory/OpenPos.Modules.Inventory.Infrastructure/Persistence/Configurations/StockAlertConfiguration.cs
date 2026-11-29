// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="StockAlert"/> to its table.</summary>
internal sealed class StockAlertConfiguration : IEntityTypeConfiguration<StockAlert>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StockAlert> builder)
    {
        builder.ToTable("stock_alerts");
        builder.HasKey(alert => alert.Id);
        builder.Property(alert => alert.Threshold).HasColumnType("numeric(19,3)");
        builder.Property(alert => alert.OnHandAtTrigger).HasColumnType("numeric(19,3)");
        builder.Property(alert => alert.Status).HasUpperSnakeConversion(20);
        builder.HasIndex(alert => new { alert.BranchId, alert.VariantId }).IsUnique().HasFilter("status = 'ACTIVE'");
        builder.HasIndex(alert => new { alert.BranchId, alert.Status });
    }
}
