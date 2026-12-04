// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain.Coupons;

/// <summary>How the value of a coupon is read (CLI-03 RN-5).</summary>
public enum CouponType
{
    /// <summary>A percentage of the discountable amount (0 to 100).</summary>
    Percent,

    /// <summary>A fixed amount of money.</summary>
    Amount,
}

/// <summary>Whether a coupon can be used (CLI-03 RN-5).</summary>
public enum CouponStatus
{
    /// <summary>The coupon can be applied.</summary>
    Active,

    /// <summary>The coupon was retired: it keeps its history but cannot be applied.</summary>
    Archived,
}

/// <summary>Why a coupon cannot be used on a sale: the <c>reason</c> extension of COUPON_INVALID (CLI-03 RN-6).</summary>
public enum CouponInvalidReason
{
    /// <summary>No coupon has that code.</summary>
    NotFound,

    /// <summary>The coupon is archived.</summary>
    Inactive,

    /// <summary>The coupon is not valid yet.</summary>
    NotStarted,

    /// <summary>The coupon has expired.</summary>
    Expired,

    /// <summary>The purchase is below the minimum of the coupon.</summary>
    MinPurchase,

    /// <summary>The coupon reached its maximum number of uses.</summary>
    Exhausted,

    /// <summary>The coupon limits the uses per customer and the sale has no identified customer.</summary>
    CustomerRequired,

    /// <summary>The customer reached the maximum number of uses of the coupon.</summary>
    CustomerExhausted,
}
