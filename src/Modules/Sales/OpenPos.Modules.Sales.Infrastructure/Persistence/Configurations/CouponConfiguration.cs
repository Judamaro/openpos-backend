// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping of the coupons (CLI-03 RN-5).</summary>
internal sealed class CouponConfiguration : IEntityTypeConfiguration<Coupon>
{
    public void Configure(EntityTypeBuilder<Coupon> builder)
    {
        builder.ToTable(
            "coupons",
            table =>
            {
                table.HasCheckConstraint("ck_coupons_type", "type IN ('PERCENT', 'AMOUNT')");
                table.HasCheckConstraint("ck_coupons_status", "status IN ('ACTIVE', 'ARCHIVED')");
                table.HasCheckConstraint("ck_coupons_value", "value > 0 AND (type = 'AMOUNT' OR value <= 100)");
                table.HasCheckConstraint("ck_coupons_limits", "(min_purchase IS NULL OR min_purchase >= 0) AND (max_uses IS NULL OR max_uses >= 1) AND (max_uses_per_customer IS NULL OR max_uses_per_customer >= 1)");
                table.HasCheckConstraint("ck_coupons_validity", "valid_to IS NULL OR valid_to > valid_from");
            });
        builder.HasKey(coupon => coupon.Id);
        builder.Property(coupon => coupon.Id).ValueGeneratedNever();
        builder.Ignore(coupon => coupon.DomainEvents);
        builder.Property(coupon => coupon.Code).IsRequired().HasMaxLength(30);
        builder.Property(coupon => coupon.Type).HasUpperSnakeConversion(10);
        builder.Property(coupon => coupon.Status).HasUpperSnakeConversion(10);
        builder.Property(coupon => coupon.Value).HasColumnType("numeric(19,4)");
        builder.Property(coupon => coupon.MinPurchase).HasColumnType("numeric(19,4)");

        // The code is stored upper case, so the unique index makes it unique without distinguishing case.
        builder.HasIndex(coupon => coupon.Code).IsUnique();
    }
}

/// <summary>EF Core mapping of the uses of the coupons (CLI-03 RN-6).</summary>
internal sealed class CouponRedemptionConfiguration : IEntityTypeConfiguration<CouponRedemption>
{
    public void Configure(EntityTypeBuilder<CouponRedemption> builder)
    {
        builder.ToTable("coupon_redemptions");
        builder.HasKey(redemption => redemption.Id);
        builder.Property(redemption => redemption.Id).ValueGeneratedNever();
        builder.Property(redemption => redemption.Amount).HasColumnType("numeric(19,4)");
        builder.HasOne<Coupon>().WithMany().HasForeignKey(redemption => redemption.CouponId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Sale>().WithMany().HasForeignKey(redemption => redemption.SaleId).OnDelete(DeleteBehavior.Restrict);

        // One use per sale: a retried complete never counts twice.
        builder.HasIndex(redemption => redemption.SaleId).IsUnique();
        builder.HasIndex(redemption => new { redemption.CouponId, redemption.CustomerId }).HasFilter("released_at IS NULL");
    }
}
