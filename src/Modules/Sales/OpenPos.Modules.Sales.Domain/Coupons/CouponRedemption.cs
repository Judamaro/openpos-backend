// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain.Coupons;

/// <summary>The use of a coupon by a completed sale (CLI-03 RN-6): one per sale, released (not deleted) when the sale is voided.</summary>
public sealed class CouponRedemption : AuditedRow
{
    /// <summary>Required by Entity Framework Core.</summary>
    private CouponRedemption()
    {
    }

    /// <summary>Gets the redemption id.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the coupon.</summary>
    public Guid CouponId { get; private set; }

    /// <summary>Gets the sale that used it.</summary>
    public Guid SaleId { get; private set; }

    /// <summary>Gets the customer of the sale (the system customer for an anonymous sale).</summary>
    public Guid CustomerId { get; private set; }

    /// <summary>Gets the discount the coupon gave.</summary>
    public decimal Amount { get; private set; }

    /// <summary>Gets when the sale used the coupon.</summary>
    public DateTimeOffset RedeemedAt { get; private set; }

    /// <summary>Gets when the use was given back by the void of the sale, or <c>null</c> while it counts.</summary>
    public DateTimeOffset? ReleasedAt { get; private set; }

    /// <summary>Records the use of a coupon.</summary>
    /// <param name="couponId">The coupon.</param>
    /// <param name="saleId">The sale.</param>
    /// <param name="customerId">The customer of the sale.</param>
    /// <param name="amount">The discount the coupon gave.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>The redemption.</returns>
    public static CouponRedemption Create(Guid couponId, Guid saleId, Guid customerId, decimal amount, DateTimeOffset now) =>
        new() { Id = Guid.CreateVersion7(), CouponId = couponId, SaleId = saleId, CustomerId = customerId, Amount = amount, RedeemedAt = now };

    /// <summary>Gives the use back (the sale was voided).</summary>
    /// <param name="now">The current instant.</param>
    public void Release(DateTimeOffset now) => ReleasedAt ??= now;
}
