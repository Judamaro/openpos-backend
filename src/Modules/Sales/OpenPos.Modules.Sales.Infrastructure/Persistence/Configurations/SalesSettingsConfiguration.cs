// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping of the single-row sales settings (PAG-03 RN-7).</summary>
internal sealed class SalesSettingsConfiguration : IEntityTypeConfiguration<SalesSettings>
{
    public void Configure(EntityTypeBuilder<SalesSettings> builder)
    {
        builder.ToTable(
            "sales_settings",
            table =>
            {
                table.HasCheckConstraint("ck_sales_settings_single_row", "id = 1");
                table.HasCheckConstraint("ck_sales_settings_layaway", "layaway_min_deposit_percent >= 0 AND layaway_min_deposit_percent <= 100 AND layaway_days >= 1 AND layaway_days <= 365");
            });
        builder.HasKey(settings => settings.Id);
        builder.Property(settings => settings.Id).ValueGeneratedNever();
        builder.Property(settings => settings.LayawayMinDepositPercent).HasColumnType("numeric(5,2)");
    }
}
