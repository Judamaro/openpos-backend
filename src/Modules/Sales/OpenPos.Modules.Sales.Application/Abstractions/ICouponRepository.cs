// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Abstractions;

/// <summary>Persistence port of the coupons and their redemptions (CLI-03). Everything runs in the transaction of the shared <c>IDbSession</c>.</summary>
public interface ICouponRepository
{
    /// <summary>The coupon (tracked), or <c>null</c>.</summary>
    /// <param name="id">The coupon.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The coupon.</returns>
    Task<Coupon?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The coupon with a normalized code (untracked), or <c>null</c>.</summary>
    /// <param name="code">The code, trimmed and upper case.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The coupon.</returns>
    Task<Coupon?> FindByCodeAsync(string code, CancellationToken cancellationToken);

    /// <summary>The coupons, by code, optionally of one status (untracked).</summary>
    /// <param name="status">The status, or <c>null</c> for all.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The coupons.</returns>
    Task<IReadOnlyList<Coupon>> ListAsync(CouponStatus? status, CancellationToken cancellationToken);

    /// <summary>Whether another coupon already has the code.</summary>
    /// <param name="code">The normalized code.</param>
    /// <param name="exceptId">A coupon to ignore, or <c>null</c>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>true</c> when taken.</returns>
    Task<bool> CodeExistsAsync(string code, Guid? exceptId, CancellationToken cancellationToken);

    /// <summary>Starts tracking a coupon.</summary>
    /// <param name="coupon">The coupon.</param>
    void Add(Coupon coupon);

    /// <summary>Stops the existence of a coupon.</summary>
    /// <param name="coupon">The coupon.</param>
    void Remove(Coupon coupon);

    /// <summary><c>SELECT ... FOR UPDATE</c> of the coupon row: the uses are counted after it, so two sales for the last use are serialized.</summary>
    /// <param name="id">The coupon.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The coupon (untracked) read after the lock, or <c>null</c> when it does not exist.</returns>
    Task<Coupon?> LockAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>How many times each coupon was used (releases excluded); coupons never used are absent.</summary>
    /// <param name="ids">The coupons.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The uses by coupon.</returns>
    Task<IReadOnlyDictionary<Guid, int>> CountUsesAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken);

    /// <summary>How many times a customer used a coupon (releases excluded).</summary>
    /// <param name="couponId">The coupon.</param>
    /// <param name="customerId">The customer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The uses.</returns>
    Task<int> CountCustomerUsesAsync(Guid couponId, Guid customerId, CancellationToken cancellationToken);

    /// <summary>Whether the coupon was ever used, released or not.</summary>
    /// <param name="couponId">The coupon.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>true</c> when there is a redemption.</returns>
    Task<bool> HasRedemptionsAsync(Guid couponId, CancellationToken cancellationToken);

    /// <summary>The redemption of a sale (tracked), or <c>null</c>.</summary>
    /// <param name="saleId">The sale.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The redemption.</returns>
    Task<CouponRedemption?> FindRedemptionAsync(Guid saleId, CancellationToken cancellationToken);

    /// <summary>Starts tracking a redemption.</summary>
    /// <param name="redemption">The redemption.</param>
    void AddRedemption(CouponRedemption redemption);
}
