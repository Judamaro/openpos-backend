// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping of discount reason.</summary>
internal sealed class DiscountReasonConfiguration : IEntityTypeConfiguration<DiscountReasonRow>
{
    public void Configure(EntityTypeBuilder<DiscountReasonRow> builder)
    {
        builder.ToTable("discount_reasons");
        builder.HasKey(reason => reason.Code);
        builder.Property(reason => reason.Code).HasMaxLength(40);
        builder.Property(reason => reason.Name).IsRequired().HasMaxLength(120);
        builder.Property(reason => reason.Status).IsRequired().HasMaxLength(20);
    }
}
