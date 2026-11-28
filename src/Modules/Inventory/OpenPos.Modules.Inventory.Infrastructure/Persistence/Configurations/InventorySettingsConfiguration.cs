// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="InventorySettings"/> to its table.</summary>
internal sealed class InventorySettingsConfiguration : IEntityTypeConfiguration<InventorySettings>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<InventorySettings> builder)
    {
        builder.ToTable("inventory_settings", table => table.HasCheckConstraint("ck_inventory_settings_single_row", "id = 1"));
        builder.HasKey(settings => settings.Id);
        builder.Property(settings => settings.Id).ValueGeneratedNever();
        builder.Property(settings => settings.AdjustmentApprovalThreshold).HasColumnType("numeric(19,4)");
    }
}
