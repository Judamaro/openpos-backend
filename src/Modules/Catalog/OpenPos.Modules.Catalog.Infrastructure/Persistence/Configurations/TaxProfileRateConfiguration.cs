// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Configurations;

/// <summary>Maps the rates of a tax profile to the <c>catalog</c> schema.</summary>
internal sealed class TaxProfileRateConfiguration : IEntityTypeConfiguration<TaxProfileRate>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<TaxProfileRate> builder)
    {
        builder.ToTable("tax_profile_rates");
        builder.HasKey(profileRate => new { profileRate.ProfileId, profileRate.RateId });
        builder.HasOne<TaxRate>().WithMany().HasForeignKey(profileRate => profileRate.RateId).OnDelete(DeleteBehavior.Restrict);
    }
}
