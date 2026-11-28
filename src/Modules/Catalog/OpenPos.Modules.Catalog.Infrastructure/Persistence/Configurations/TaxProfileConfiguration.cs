// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Configurations;

/// <summary>Maps tax profiles to the <c>catalog</c> schema.</summary>
internal sealed class TaxProfileConfiguration : IEntityTypeConfiguration<TaxProfile>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<TaxProfile> builder)
    {
        builder.ToTable("tax_profiles");
        builder.HasKey(profile => profile.Id);
        builder.Ignore(profile => profile.DomainEvents);
        builder.Ignore(profile => profile.RateIds);
        builder.Property(profile => profile.Name).IsRequired().HasMaxLength(100);
        builder.Property(profile => profile.Status).HasUpperSnakeConversion(20);
        builder.HasIndex(profile => profile.IsDefault).IsUnique().HasFilter("is_default");
        builder.HasMany(profile => profile.Rates).WithOne().HasForeignKey(rate => rate.ProfileId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(profile => profile.Rates).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
