// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Persistence.Repositories;

/// <summary>Row of the loyalty account query.</summary>
internal sealed class LoyaltyAccountRow
{
    public Guid Id { get; set; }

    public bool IsSystem { get; set; }

    public string Status { get; set; } = string.Empty;

    public long Balance { get; set; }
}

/// <summary><see cref="ILoyaltyRepository"/>: EF Core for the ledger lines and the settings, Dapper for the lock and the balance.</summary>
internal sealed class LoyaltyRepository(CustomersDbContext db, IDbSession session) : ILoyaltyRepository
{
    /// <inheritdoc />
    public async Task<LoyaltyAccount?> LockAccountAsync(Guid customerId, CancellationToken cancellationToken)
    {
        // The row lock first; the balance statement that follows starts after the lock is held, so it sees what a concurrent writer committed.
        var locked = await session.QueryFirstOrDefaultAsync<int?>("SELECT 1 FROM customers.customers WHERE id = @customerId FOR UPDATE", new { customerId }, cancellationToken);
        return locked is null ? null : await GetAccountAsync(customerId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<LoyaltyAccount?> GetAccountAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var row = await session.QueryFirstOrDefaultAsync<LoyaltyAccountRow>(
            "SELECT c.id, c.is_system, c.status, coalesce((SELECT sum(e.points) FROM customers.customer_loyalty_entries e WHERE e.customer_id = c.id), 0) AS balance FROM customers.customers c WHERE c.id = @customerId",
            new { customerId },
            cancellationToken);
        return row is null ? null : new LoyaltyAccount(row.Id, row.IsSystem, row.Status == "ANONYMIZED", (int)row.Balance, row.Status == "ARCHIVED");
    }

    /// <inheritdoc />
    public Task<bool> HasEntriesAsync(Guid customerId, CancellationToken cancellationToken) =>
        db.LoyaltyEntries.AsNoTracking().AnyAsync(entry => entry.CustomerId == customerId, cancellationToken);

    /// <inheritdoc />
    public void Add(CustomerLoyaltyEntry entry) => db.LoyaltyEntries.Add(entry);

    /// <inheritdoc />
    public Task<CustomerLoyaltyEntry?> FindBySaleAsync(Guid saleId, LoyaltyEntryType type, CancellationToken cancellationToken) =>
        db.LoyaltyEntries.AsNoTracking().FirstOrDefaultAsync(entry => entry.SaleId == saleId && entry.Type == type, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<CustomerLoyaltyEntry>> ListEntriesAsync(Guid customerId, long? afterSeq, int limit, CancellationToken cancellationToken)
    {
        // The seq identity is assigned under the row lock of the customer, so seq order is ledger order.
        var query = db.LoyaltyEntries.AsNoTracking().Where(entry => entry.CustomerId == customerId);
        if (afterSeq is { } after)
        {
            query = query.Where(entry => entry.Seq < after);
        }

        return await query.OrderByDescending(entry => entry.Seq).Take(limit).ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<(LoyaltySettings Settings, bool Stored)> GetSettingsAsync(CancellationToken cancellationToken)
    {
        var row = await db.LoyaltySettings.AsNoTracking().SingleOrDefaultAsync(settings => settings.Id == 1, cancellationToken);
        return row is null ? (LoyaltySettings.Defaults(), false) : (row, true);
    }

    /// <inheritdoc />
    public async Task<LoyaltySettings> GetSettingsForUpdateAsync(CancellationToken cancellationToken)
    {
        await session.ExecuteAsync(
            """
            INSERT INTO customers.loyalty_settings (id, enabled, amount_per_point, point_value, min_points_to_redeem, created_at, updated_at, version)
            VALUES (1, false, 1000, 10, 0, now(), now(), 1)
            ON CONFLICT (id) DO NOTHING
            """,
            null,
            cancellationToken);
        return await db.LoyaltySettings.AsTracking().SingleAsync(settings => settings.Id == 1, cancellationToken);
    }
}
