// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Repositories;

/// <summary>Row of the uses count.</summary>
internal sealed class CouponUsesRow
{
    public Guid CouponId { get; set; }

    public long Uses { get; set; }
}

/// <summary><see cref="ICouponRepository"/>: EF Core for the coupons and their redemptions, Dapper for the lock and the counts.</summary>
/// <param name="db">The module DbContext.</param>
/// <param name="session">The shared database session.</param>
internal sealed class CouponStore(SalesDbContext db, IDbSession session) : ICouponRepository
{
    public Task<Coupon?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Coupons.SingleOrDefaultAsync(coupon => coupon.Id == id, cancellationToken);

    public Task<Coupon?> FindByCodeAsync(string code, CancellationToken cancellationToken) =>
        db.Coupons.AsNoTracking().SingleOrDefaultAsync(coupon => coupon.Code == code, cancellationToken);

    public async Task<IReadOnlyList<Coupon>> ListAsync(CouponStatus? status, CancellationToken cancellationToken) =>
        await db.Coupons.AsNoTracking()
            .Where(coupon => status == null || coupon.Status == status)
            .OrderBy(coupon => coupon.Code).ThenBy(coupon => coupon.Id)
            .ToListAsync(cancellationToken);

    public Task<bool> CodeExistsAsync(string code, Guid? exceptId, CancellationToken cancellationToken) =>
        db.Coupons.AsNoTracking().AnyAsync(coupon => coupon.Code == code && (exceptId == null || coupon.Id != exceptId), cancellationToken);

    public void Add(Coupon coupon) => db.Coupons.Add(coupon);

    public void Remove(Coupon coupon) => db.Coupons.Remove(coupon);

    public async Task<Coupon?> LockAsync(Guid id, CancellationToken cancellationToken)
    {
        // The row lock first; the read that follows starts after the lock is held, so it sees what a concurrent writer committed.
        var locked = await session.ExecuteScalarAsync<Guid?>("SELECT id FROM sales.coupons WHERE id = @id FOR UPDATE", new { id }, cancellationToken);
        return locked is null ? null : await db.Coupons.AsNoTracking().SingleOrDefaultAsync(coupon => coupon.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> CountUsesAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var list = ids.Distinct().ToArray();
        if (list.Length == 0)
        {
            return new Dictionary<Guid, int>();
        }

        var rows = await session.QueryAsync<CouponUsesRow>(
            "SELECT coupon_id AS CouponId, count(*) AS Uses FROM sales.coupon_redemptions WHERE coupon_id = ANY(@ids) AND released_at IS NULL GROUP BY coupon_id",
            new { ids = list },
            cancellationToken);
        return rows.ToDictionary(row => row.CouponId, row => (int)row.Uses);
    }

    public async Task<int> CountCustomerUsesAsync(Guid couponId, Guid customerId, CancellationToken cancellationToken) =>
        (int)await session.ExecuteScalarAsync<long>(
            "SELECT count(*) FROM sales.coupon_redemptions WHERE coupon_id = @couponId AND customer_id = @customerId AND released_at IS NULL",
            new { couponId, customerId },
            cancellationToken);

    public async Task<bool> HasRedemptionsAsync(Guid couponId, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<long>("SELECT count(*) FROM sales.coupon_redemptions WHERE coupon_id = @couponId", new { couponId }, cancellationToken) > 0;

    public Task<CouponRedemption?> FindRedemptionAsync(Guid saleId, CancellationToken cancellationToken) =>
        db.CouponRedemptions.SingleOrDefaultAsync(redemption => redemption.SaleId == saleId, cancellationToken);

    public void AddRedemption(CouponRedemption redemption) => db.CouponRedemptions.Add(redemption);
}
