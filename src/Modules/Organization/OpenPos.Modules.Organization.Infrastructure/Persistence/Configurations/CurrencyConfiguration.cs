// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="CurrencyEntry"/> to its table.</summary>
internal sealed class CurrencyConfiguration : IEntityTypeConfiguration<CurrencyEntry>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CurrencyEntry> builder)
    {
        builder.ToTable("currencies");
        builder.HasKey(currency => currency.Code);
        builder.Property(currency => currency.Code).HasMaxLength(3).IsFixedLength();
        builder.Property(currency => currency.Name).IsRequired().HasMaxLength(100);
        builder.Property(currency => currency.Symbol).IsRequired().HasMaxLength(10);
    }
}
