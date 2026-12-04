// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain.Coupons;

/// <summary>Pure rules of the coupons (CLI-03 RN-5 and RN-6): the shape of the fields, the validity reasons and the discount they give.</summary>
public static class CouponRules
{
    /// <summary>The largest amount of money, so the numeric(19,4) columns never overflow.</summary>
    public const decimal MaxAmount = 999_999_999_999m;

    private static readonly System.Text.RegularExpressions.Regex CodePattern = new("^[A-Z0-9-]{4,30}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Whether a normalized code has the right shape.</summary>
    /// <param name="code">The code, trimmed and upper case.</param>
    /// <returns><c>true</c> when it is 4 to 30 characters of <c>A-Z0-9-</c>.</returns>
    public static bool IsValidCode(string code) => CodePattern.IsMatch(code);

    /// <summary>Whether the value fits the type: a percentage above 0 up to 100 with 2 decimals, or an amount above 0 with 4 decimals.</summary>
    /// <param name="type">The type.</param>
    /// <param name="value">The value.</param>
    /// <returns><c>true</c> when valid.</returns>
    public static bool IsValidValue(CouponType type, decimal value) =>
        type == CouponType.Percent
            ? value is > 0m and <= 100m && decimal.Round(value, 2) == value
            : value > 0m && value <= MaxAmount && decimal.Round(value, 4) == value;

    /// <summary>
    /// Why a coupon cannot be used now, or <c>null</c> when it can. Checked in this order: status, start, expiry, minimum purchase, the customer, the
    /// total uses and the uses of the customer.
    /// </summary>
    /// <param name="coupon">The coupon.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="purchase">The purchase amount (the lines after their own discounts, before the document discount).</param>
    /// <param name="hasCustomer">Whether the sale has an identified customer (not Consumidor final).</param>
    /// <param name="uses">How many times the coupon was used (not released).</param>
    /// <param name="customerUses">How many times the customer of the sale used it.</param>
    /// <returns>The reason, or <c>null</c>.</returns>
    public static CouponInvalidReason? Check(Coupon coupon, DateTimeOffset now, decimal purchase, bool hasCustomer, int uses, int customerUses)
    {
        if (coupon.Status != CouponStatus.Active)
        {
            return CouponInvalidReason.Inactive;
        }

        if (now < coupon.ValidFrom)
        {
            return CouponInvalidReason.NotStarted;
        }

        if (coupon.ValidTo is { } validTo && now > validTo)
        {
            return CouponInvalidReason.Expired;
        }

        if (coupon.MinPurchase is { } minimum && purchase < minimum)
        {
            return CouponInvalidReason.MinPurchase;
        }

        if (coupon.MaxUsesPerCustomer is not null && !hasCustomer)
        {
            return CouponInvalidReason.CustomerRequired;
        }

        if (coupon.MaxUses is { } maxUses && uses >= maxUses)
        {
            return CouponInvalidReason.Exhausted;
        }

        return coupon.MaxUsesPerCustomer is { } perCustomer && customerUses >= perCustomer ? CouponInvalidReason.CustomerExhausted : null;
    }

    /// <summary>The upper snake name of a reason (the value of the <c>reason</c> extension).</summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The name.</returns>
    public static string ReasonName(CouponInvalidReason reason) =>
        reason switch
        {
            CouponInvalidReason.NotFound => "NOT_FOUND",
            CouponInvalidReason.Inactive => "INACTIVE",
            CouponInvalidReason.NotStarted => "NOT_STARTED",
            CouponInvalidReason.Expired => "EXPIRED",
            CouponInvalidReason.MinPurchase => "MIN_PURCHASE",
            CouponInvalidReason.Exhausted => "EXHAUSTED",
            CouponInvalidReason.CustomerRequired => "CUSTOMER_REQUIRED",
            _ => "CUSTOMER_EXHAUSTED",
        };

    /// <summary>The discount input a coupon gives over a base: a percentage as it is, an amount capped to what can be discounted.</summary>
    /// <param name="coupon">The coupon.</param>
    /// <param name="discountableBase">What the lines that accept a discount are worth after their own discounts.</param>
    /// <returns>The discount kind and value.</returns>
    public static DiscountInput DiscountFor(Coupon coupon, decimal discountableBase) =>
        coupon.Type == CouponType.Percent
            ? new DiscountInput(DiscountKind.Percent, coupon.Value)
            : new DiscountInput(DiscountKind.Amount, Math.Min(coupon.Value, discountableBase));
}
