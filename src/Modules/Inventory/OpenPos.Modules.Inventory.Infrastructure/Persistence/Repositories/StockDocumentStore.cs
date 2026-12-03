// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Repositories;

/// <summary>Persistence of the physical counts and stock transfers: numbering, row locks and loading the aggregates. Everything shares the request transaction.</summary>
/// <param name="db">The module DbContext.</param>
/// <param name="session">The shared database session (Dapper and transaction).</param>
internal sealed class StockDocumentStore(InventoryDbContext db, IDbSession session) : IStockCountRepository, IStockTransferRepository
{
    private const string CountKind = "COUNT";
    private const string TransferKind = "TRANSFER";

    /// <inheritdoc />
    public void Add(StockCount count) => db.StockCounts.Add(count);

    /// <inheritdoc />
    public void Add(StockTransfer transfer) => db.StockTransfers.Add(transfer);

    /// <inheritdoc />
    async Task<StockCount?> IStockCountRepository.GetForUpdateAsync(Guid id, CancellationToken cancellationToken)
    {
        var locked = await session.QueryAsync<Guid>("SELECT id FROM inventory.stock_counts WHERE id = @id FOR UPDATE", new { id }, cancellationToken);
        return locked.Any()
            ? await db.StockCounts.Include(count => count.Lines).SingleAsync(count => count.Id == id, cancellationToken)
            : null;
    }

    /// <inheritdoc />
    async Task<StockTransfer?> IStockTransferRepository.GetForUpdateAsync(Guid id, CancellationToken cancellationToken)
    {
        var locked = await session.QueryAsync<Guid>("SELECT id FROM inventory.stock_transfers WHERE id = @id FOR UPDATE", new { id }, cancellationToken);
        return locked.Any()
            ? await db.StockTransfers.Include(transfer => transfer.Lines).SingleAsync(transfer => transfer.Id == id, cancellationToken)
            : null;
    }

    /// <inheritdoc />
    public async Task<bool> HasCountInProgressAsync(Guid branchId, CancellationToken cancellationToken)
    {
        var found = await session.QueryAsync<Guid>(
            "SELECT id FROM inventory.stock_counts WHERE branch_id = @branchId AND status IN ('OPEN', 'SUBMITTED') LIMIT 1",
            new { branchId },
            cancellationToken);
        return found.Any();
    }

    /// <inheritdoc />
    public Task<long> NextNumberAsync(Guid branchId, CancellationToken cancellationToken) => NextAsync(CountKind, branchId, cancellationToken);

    /// <inheritdoc />
    public Task<long> NextNumberAsync(CancellationToken cancellationToken) => NextAsync(TransferKind, Guid.Empty, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> VariantIdsWithStockAsync(Guid branchId, CancellationToken cancellationToken) =>
        [.. await session.QueryAsync<Guid>("SELECT variant_id FROM inventory.stock_levels WHERE branch_id = @branchId ORDER BY variant_id", new { branchId }, cancellationToken)];

    private async Task<long> NextAsync(string kind, Guid scopeId, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<long>(
            """
            INSERT INTO inventory.stock_document_counters (kind, scope_id, last_number) VALUES (@kind, @scopeId, 1)
            ON CONFLICT (kind, scope_id) DO UPDATE SET last_number = stock_document_counters.last_number + 1
            RETURNING last_number
            """,
            new { kind, scopeId },
            cancellationToken);
}
