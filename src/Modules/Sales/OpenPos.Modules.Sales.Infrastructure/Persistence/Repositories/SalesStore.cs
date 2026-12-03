// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Repositories;

/// <summary>Loads and saves the sale aggregate and reads the discount and void reasons. Everything shares the request transaction.</summary>
/// <param name="db">The db.</param>
/// <param name="session">The session.</param>
internal sealed class SalesStore(SalesDbContext db, IDbSession session) : ISaleRepository, ISalesUnitOfWork, IDiscountReasonRepository, IVoidReasonRepository
{
    public Task<Sale?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Sales
            .Include(sale => sale.Lines)
            .ThenInclude(line => line.Taxes)
            .Include(sale => sale.Payments)
            .AsSplitQuery()
            .SingleOrDefaultAsync(sale => sale.Id == id, cancellationToken);

    public async Task<bool> LockAsync(Guid id, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<Guid?>("SELECT id FROM sales.sales WHERE id = @id FOR UPDATE", new { id }, cancellationToken) is not null;

    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) =>
        db.Sales.AsNoTracking().AnyAsync(sale => sale.Id == id, cancellationToken);

    public void Add(Sale sale) => db.Sales.Add(sale);

    public void Remove(Sale sale) => db.Sales.Remove(sale);

    public Task LockRegisterParkingAsync(Guid registerId, CancellationToken cancellationToken) =>
        session.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", new { key = $"sales.parking:{registerId}" }, cancellationToken);

    public async Task<int> CountParkedAsync(Guid registerId, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<int>("SELECT count(*)::int FROM sales.sales WHERE register_id = @registerId AND status = 'PARKED'", new { registerId }, cancellationToken);

    public async Task<IReadOnlyList<Guid>> ClaimStaleDraftIdsAsync(DateTimeOffset cutoff, int limit, CancellationToken cancellationToken) =>
        [.. await session.QueryAsync<Guid>(
            """
            SELECT id FROM sales.sales
             WHERE status IN ('DRAFT', 'PARKED') AND last_activity_at < @cutoff
             ORDER BY last_activity_at, id
             LIMIT @limit
             FOR UPDATE SKIP LOCKED
            """,
            new { cutoff, limit },
            cancellationToken)];

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public async Task<IReadOnlySet<Guid>> FindExistingPaymentIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.ToArray();
        return (await db.Payments.AsNoTracking().Where(payment => wanted.Contains(payment.Id)).Select(payment => payment.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    public void SetExpectedVersion<TEntity>(TEntity entity, int expectedVersion)
        where TEntity : class, IVersioned => db.SetExpectedVersion(entity, expectedVersion);

    public void DiscardChanges() => db.ChangeTracker.Clear();

    public async Task<DiscountReasonInfo?> FindAsync(string code, CancellationToken cancellationToken)
    {
        var row = await db.DiscountReasons.AsNoTracking().SingleOrDefaultAsync(reason => reason.Code == code, cancellationToken);
        return row is null ? null : new DiscountReasonInfo(row.Code, row.Name, row.Status == "ACTIVE");
    }

    public async Task<IReadOnlyList<DiscountReasonInfo>> ListAsync(bool activeOnly, CancellationToken cancellationToken)
    {
        var rows = await db.DiscountReasons.AsNoTracking()
            .Where(reason => !activeOnly || reason.Status == "ACTIVE")
            .OrderBy(reason => reason.SortOrder).ThenBy(reason => reason.Code)
            .ToListAsync(cancellationToken);
        return [.. rows.Select(reason => new DiscountReasonInfo(reason.Code, reason.Name, reason.Status == "ACTIVE"))];
    }

    async Task<VoidReasonInfo?> IVoidReasonRepository.FindAsync(string code, CancellationToken cancellationToken)
    {
        var row = await db.VoidReasons.AsNoTracking().SingleOrDefaultAsync(reason => reason.Code == code, cancellationToken);
        return row is null ? null : new VoidReasonInfo(row.Code, row.Name, row.Status == "ACTIVE");
    }

    async Task<IReadOnlyList<VoidReasonInfo>> IVoidReasonRepository.ListAsync(bool activeOnly, CancellationToken cancellationToken)
    {
        var rows = await db.VoidReasons.AsNoTracking()
            .Where(reason => !activeOnly || reason.Status == "ACTIVE")
            .OrderBy(reason => reason.SortOrder).ThenBy(reason => reason.Code)
            .ToListAsync(cancellationToken);
        return [.. rows.Select(reason => new VoidReasonInfo(reason.Code, reason.Name, reason.Status == "ACTIVE"))];
    }
}
