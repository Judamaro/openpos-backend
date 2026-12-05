// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping of the single-row loyalty settings (CLI-03 RN-1).</summary>
internal sealed class LoyaltySettingsConfiguration : IEntityTypeConfiguration<LoyaltySettings>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<LoyaltySettings> builder)
    {
        builder.ToTable(
            "loyalty_settings",
            table =>
            {
                table.HasCheckConstraint("ck_loyalty_settings_single_row", "id = 1");
                table.HasCheckConstraint("ck_loyalty_settings_rules", "amount_per_point > 0 AND point_value > 0 AND min_points_to_redeem >= 0");
            });
        builder.HasKey(settings => settings.Id);
        builder.Property(settings => settings.Id).ValueGeneratedNever();
        builder.Property(settings => settings.AmountPerPoint).HasColumnType("numeric(19,4)");
        builder.Property(settings => settings.PointValue).HasColumnType("numeric(19,4)");
    }
}
