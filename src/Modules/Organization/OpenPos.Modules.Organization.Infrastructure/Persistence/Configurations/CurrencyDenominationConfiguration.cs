// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="CurrencyDenomination"/> to its table.</summary>
internal sealed class CurrencyDenominationConfiguration : IEntityTypeConfiguration<CurrencyDenomination>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CurrencyDenomination> builder)
    {
        builder.ToTable("currency_denominations");
        builder.HasKey(denomination => denomination.Id);
        builder.Property(denomination => denomination.CurrencyCode).IsRequired().HasMaxLength(3).IsFixedLength();
        builder.Property(denomination => denomination.Value).HasColumnType("numeric(19,4)");
        builder.Property(denomination => denomination.Kind).HasUpperSnakeConversion(10);
        builder.HasIndex(denomination => new { denomination.CurrencyCode, denomination.Value, denomination.Kind }).IsUnique();
        builder.HasOne<CurrencyEntry>().WithMany().HasForeignKey(denomination => denomination.CurrencyCode).OnDelete(DeleteBehavior.Cascade);
    }
}
