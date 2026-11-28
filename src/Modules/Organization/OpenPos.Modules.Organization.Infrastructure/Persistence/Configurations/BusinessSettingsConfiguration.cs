// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="BusinessSettings"/> to its table.</summary>
internal sealed class BusinessSettingsConfiguration : IEntityTypeConfiguration<BusinessSettings>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<BusinessSettings> builder)
    {
        builder.ToTable("business_settings");
        builder.HasKey(settings => settings.Id);
        builder.Ignore(settings => settings.DomainEvents);
        builder.Ignore(settings => settings.IsCurrencyLocked);
        builder.Property(settings => settings.LegalName).IsRequired().HasMaxLength(200);
        builder.Property(settings => settings.TradeName).HasMaxLength(200);
        builder.Property(settings => settings.TaxId).IsRequired().HasMaxLength(30);
        builder.Property(settings => settings.Address).HasMaxLength(300);
        builder.Property(settings => settings.City).HasMaxLength(100);
        builder.Property(settings => settings.CountryCode).IsRequired().HasMaxLength(2).IsFixedLength();
        builder.Property(settings => settings.BaseCurrency).IsRequired().HasMaxLength(3).IsFixedLength();
        builder.Property(settings => settings.Timezone).IsRequired().HasMaxLength(64);
        builder.Property(settings => settings.Locale).IsRequired().HasMaxLength(20);
        builder.Property(settings => settings.RoundingMode).HasUpperSnakeConversion(20);
        builder.Property(settings => settings.CashRoundingIncrement).HasColumnType("numeric(19,4)");
        builder.Property(settings => settings.PricesIncludeTax).HasDefaultValue(true);
        builder.Property(settings => settings.RequireDiscountReason).HasDefaultValue(true);
        builder.HasOne<CurrencyEntry>().WithMany().HasForeignKey(settings => settings.BaseCurrency).OnDelete(DeleteBehavior.Restrict);
    }
}
