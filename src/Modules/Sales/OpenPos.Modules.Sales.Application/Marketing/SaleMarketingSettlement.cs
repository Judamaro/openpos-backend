// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Marketing;

/// <summary>
/// What a sale takes from and gives to the marketing programs when it completes, shared by <c>complete</c> (PAG-01) and by the last payment of a
/// layaway (PAG-03 RN-3), and what a void gives back (CLI-03 RN-2 to RN-6). It runs in the transaction of the sale, so a rejection leaves nothing behind.
/// </summary>
/// <remarks>
/// Lock order of every path that completes a sale, online or offline (<c>SaleSyncApplier</c>): the row of the customer, then the coupon, then the stock (an
/// online path holds its own sale row before all of them; a merge locks the sales of the duplicate before the customers, in that same order). The
/// customer lock is the <c>FOR UPDATE</c> that earning, redeeming and charging store credit take anyway, so it is taken first and the same way here, and two sales
/// of one customer never wait on each other for the coupon while holding the customer, or the other way round.
/// </remarks>
/// <param name="coupons">The coupons.</param>
/// <param name="loyalty">The loyalty ledger of the customers.</param>
/// <param name="customers">The customer directory, for the row lock.</param>
/// <param name="events">The event bus.</param>
internal sealed class SaleMarketingSettlement(ICouponRepository coupons, ICustomerLoyaltyLedger loyalty, ICustomerDirectory customers, IEventBus events)
{
    /// <summary>
    /// Redeems the points and the coupon of the sale, both checked again under their locks (the balance changed, or the last use was taken, since they
    /// were applied), and then earns the points of the sale: <c>floor(basis / amount_per_point)</c> over the total net of what was paid with STORE_CREDIT.
    /// The total is already net of a LOYALTY discount, so the redeemed amount is not subtracted twice.
    /// </summary>
    /// <param name="sale">The sale being completed, priced.</param>
    /// <param name="storeCreditPaid">What the sale pays with STORE_CREDIT.</param>
    /// <param name="now">The completion instant.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or VALIDATION_FAILED (customer_archived), INSUFFICIENT_POINTS, LOYALTY_DISABLED, CUSTOMER_REQUIRED or COUPON_INVALID.</returns>
    public async Task<Result> SettleAsync(Sale sale, decimal storeCreditPaid, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Customer before coupon: the lock order of the offline path (see the remarks).
        // An archived customer was merged into another one: its sales moved with it, so this one must be given the survivor before it completes.
        if (sale.CustomerId != CustomerIds.ConsumidorFinal
            && await customers.LockForSaleAsync(sale.CustomerId, cancellationToken) == CustomerLockStatus.Archived)
        {
            return SaleErrors.CustomerArchived();
        }

        if (sale.HasDocumentDiscount && sale.DocDiscountSource == DocDiscountSource.Loyalty && sale.EffectiveLoyaltyPoints() is var points and > 0)
        {
            var redeemed = await loyalty.RedeemAsync(sale.CustomerId, sale.Id, points, sale.DocDiscountAmount, cancellationToken);
            if (redeemed.IsFailure)
            {
                return redeemed.Error;
            }
        }

        if (sale.HasDocumentDiscount && sale.DocDiscountSource == DocDiscountSource.Coupon && sale.DocDiscountCouponId is { } couponId)
        {
            var used = await RedeemCouponAsync(sale, couponId, now, cancellationToken);
            if (used.IsFailure)
            {
                return used.Error;
            }
        }

        if (sale.CustomerId != CustomerIds.ConsumidorFinal)
        {
            await loyalty.EarnAsync(sale.CustomerId, sale.Id, sale.Total - storeCreditPaid, cancellationToken);
        }

        return Result.Success();
    }

    /// <summary>
    /// The settlement of a sale a terminal completed offline (OFF-02 RN-6): the sale is already charged, so the coupon is applied and its use counted even
    /// when it was exhausted in the meantime, and the points of the sale are earned (an offline sale redeems no points).
    /// </summary>
    /// <param name="sale">The sale being applied.</param>
    /// <param name="now">The application instant.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see cref="CouponInvalidReason.Exhausted"/> or <see cref="CouponInvalidReason.CustomerExhausted"/> when the coupon went beyond its uses, otherwise null.</returns>
    public async Task<CouponInvalidReason?> SettleOfflineAsync(Sale sale, DateTimeOffset now, CancellationToken cancellationToken)
    {
        CouponInvalidReason? overuse = null;
        if (sale.HasDocumentDiscount && sale.DocDiscountSource == DocDiscountSource.Coupon && sale.DocDiscountCouponId is { } couponId && await coupons.LockAsync(couponId, cancellationToken) is { } coupon)
        {
            var hasCustomer = sale.CustomerId != CustomerIds.ConsumidorFinal;
            var uses = (await coupons.CountUsesAsync([couponId], cancellationToken)).GetValueOrDefault(couponId);
            var customerUses = hasCustomer && coupon.MaxUsesPerCustomer is not null ? await coupons.CountCustomerUsesAsync(couponId, sale.CustomerId, cancellationToken) : 0;

            // The usage limits are judged on their own: the sale is already charged, so an expired or inactive coupon is no reason to hide that it was also used up.
            if (coupon.MaxUses is { } maxUses && uses >= maxUses)
            {
                overuse = CouponInvalidReason.Exhausted;
            }
            else if (hasCustomer && coupon.MaxUsesPerCustomer is { } perCustomer && customerUses >= perCustomer)
            {
                overuse = CouponInvalidReason.CustomerExhausted;
            }

            coupons.AddRedemption(CouponRedemption.Create(couponId, sale.Id, sale.CustomerId, sale.DocDiscountAmount, now));
            await events.PublishAsync(new CouponRedeemed(couponId, coupon.Code, sale.Id, sale.CustomerId, sale.DocDiscountAmount), sale.BranchId, cancellationToken);
        }

        if (sale.CustomerId != CustomerIds.ConsumidorFinal)
        {
            await loyalty.EarnAsync(sale.CustomerId, sale.Id, sale.Total, cancellationToken);
        }

        return overuse;
    }

    /// <summary>Gives back what the void of a sale releases: the points it redeemed and earned, and the use of its coupon (RN-4 and RN-6).</summary>
    /// <param name="sale">The voided sale.</param>
    /// <param name="now">The void instant.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the error of the ledger.</returns>
    public async Task<Result> ReverseAsync(Sale sale, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (sale.CustomerId != CustomerIds.ConsumidorFinal)
        {
            var reversed = await loyalty.ReverseSaleAsync(sale.Id, cancellationToken);
            if (reversed.IsFailure)
            {
                return reversed.Error;
            }
        }

        if (sale.DocDiscountSource == DocDiscountSource.Coupon && sale.DocDiscountCouponId is not null && await coupons.FindRedemptionAsync(sale.Id, cancellationToken) is { } redemption)
        {
            redemption.Release(now);
        }

        return Result.Success();
    }

    private async Task<Result> RedeemCouponAsync(Sale sale, Guid couponId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // The lock of the coupon row first: the uses are counted after it, so two sales for the last use are serialized and the second one sees the first.
        if (await coupons.LockAsync(couponId, cancellationToken) is not { } coupon)
        {
            return SaleErrors.CouponInvalid(CouponInvalidReason.NotFound);
        }

        if (await coupons.FindRedemptionAsync(sale.Id, cancellationToken) is not null)
        {
            return Result.Success();
        }

        var hasCustomer = sale.CustomerId != CustomerIds.ConsumidorFinal;
        var uses = (await coupons.CountUsesAsync([couponId], cancellationToken)).GetValueOrDefault(couponId);
        var customerUses = hasCustomer && coupon.MaxUsesPerCustomer is not null ? await coupons.CountCustomerUsesAsync(couponId, sale.CustomerId, cancellationToken) : 0;
        if (CouponRules.Check(coupon, now, sale.PurchaseAmount, hasCustomer, uses, customerUses) is { } reason)
        {
            return SaleErrors.CouponInvalid(reason);
        }

        coupons.AddRedemption(CouponRedemption.Create(couponId, sale.Id, sale.CustomerId, sale.DocDiscountAmount, now));
        await events.PublishAsync(new CouponRedeemed(couponId, coupon.Code, sale.Id, sale.CustomerId, sale.DocDiscountAmount), sale.BranchId, cancellationToken);
        return Result.Success();
    }
}
