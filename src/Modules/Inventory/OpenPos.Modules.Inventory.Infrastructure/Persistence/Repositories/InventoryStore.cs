// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Repositories;

/// <summary>Row locks, ledger inserts and the other writes of the module. Everything shares the request transaction.</summary>
/// <param name="db">The module DbContext.</param>
/// <param name="session">The shared database session (Dapper and transaction).</param>
internal sealed class InventoryStore(InventoryDbContext db, IDbSession session) :
    IStockLedgerStore,
    IAdjustmentRepository,
    IAdjustmentReasonRepository,
    IStockDiscrepancyRepository,
    IStockAlertRepository,
    IInventorySettingsStore
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, StockLevel>> LockLevelsAsync(Guid branchId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken)
    {
        var ids = variantIds.Distinct().Order().ToArray();
        if (ids.Length == 0)
        {
            return new Dictionary<Guid, StockLevel>();
        }

        // Rows that do not exist yet are created first (ascending order, DO NOTHING when another transaction got there first)...
        await session.ExecuteAsync(
            """
            INSERT INTO inventory.stock_levels (branch_id, variant_id, on_hand, reserved, avg_cost, version, created_at, updated_at)
            SELECT @branchId, v, 0, 0, 0, 1, now(), now() FROM unnest(@ids) AS v ORDER BY v
            ON CONFLICT (branch_id, variant_id) DO NOTHING
            """,
            new { branchId, ids },
            cancellationToken);

        // ...then locked in ascending variant order (INV-02 RN-2): concurrent postings that touch the same rows queue up here in the
        // same order, so they cannot deadlock, and the loser sees the winner's committed balance.
        var rows = await db.StockLevels
            .FromSqlInterpolated($"SELECT * FROM inventory.stock_levels WHERE branch_id = {branchId} AND variant_id = ANY({ids}) ORDER BY variant_id FOR UPDATE")
            .AsTracking()
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(level => level.VariantId);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, StockAlert>> GetActiveAlertsAsync(Guid branchId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken)
    {
        var ids = variantIds.ToArray();
        var alerts = await db.StockAlerts.Where(alert => alert.BranchId == branchId && alert.Status == AlertStatus.Active && ids.Contains(alert.VariantId)).ToListAsync(cancellationToken);
        return alerts.ToDictionary(alert => alert.VariantId);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<StockMovement>> GetMovementsBySourceAsync(string sourceType, Guid sourceId, CancellationToken cancellationToken) =>
        await db.StockMovements.AsNoTracking()
            .Where(movement => movement.SourceType == sourceType && movement.SourceId == sourceId)
            .OrderBy(movement => movement.CreatedAt).ThenBy(movement => movement.Id)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlySet<Guid>> VariantsWithMovementsAsync(Guid branchId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken)
    {
        var ids = variantIds.ToArray();
        var used = await session.QueryAsync<Guid>(
            "SELECT DISTINCT variant_id FROM inventory.stock_movements WHERE branch_id = @branchId AND variant_id = ANY(@ids)",
            new { branchId, ids },
            cancellationToken);
        return used.ToHashSet();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<StockReservation>> GetReservationsAsync(Guid saleId, CancellationToken cancellationToken) =>
        await db.StockReservations.AsTracking().Where(reservation => reservation.SaleId == saleId).OrderBy(reservation => reservation.VariantId).ToListAsync(cancellationToken);

    /// <inheritdoc />
    public void Add(StockReservation reservation) => db.StockReservations.Add(reservation);

    /// <inheritdoc />
    public void Remove(StockReservation reservation) => db.StockReservations.Remove(reservation);

    /// <inheritdoc />
    public void Add(StockMovement movement) => db.StockMovements.Add(movement);

    /// <inheritdoc />
    public void Add(StockAlert alert) => db.StockAlerts.Add(alert);

    /// <inheritdoc />
    public void Add(StockDiscrepancy discrepancy) => db.StockDiscrepancies.Add(discrepancy);

    /// <inheritdoc />
    public Task<int> ResolveDiscrepanciesOfSaleAsync(Guid saleId, Guid? resolvedBy, string note, DateTimeOffset now, CancellationToken cancellationToken) =>
        session.ExecuteAsync(
            """
            UPDATE inventory.stock_discrepancies
            SET status = 'RESOLVED', resolved_by = @resolvedBy, resolved_at = @now, resolution_note = @note, version = version + 1, updated_at = @now
            WHERE sale_id = @saleId AND status = 'OPEN'
            """,
            new { saleId, resolvedBy, now, note },
            cancellationToken);

    /// <inheritdoc />
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    /// <inheritdoc />
    public void DiscardChanges() => db.ChangeTracker.Clear();

    // Adjustments

    /// <inheritdoc />
    public void Add(StockAdjustment adjustment) => db.StockAdjustments.Add(adjustment);

    /// <inheritdoc />
    public Task<StockAdjustment?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.StockAdjustments.Include(adjustment => adjustment.Lines).SingleOrDefaultAsync(adjustment => adjustment.Id == id, cancellationToken);

    /// <inheritdoc />
    public async Task<long> NextNumberAsync(Guid branchId, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<long>(
            """
            INSERT INTO inventory.stock_adjustment_counters (branch_id, last_number) VALUES (@branchId, 1)
            ON CONFLICT (branch_id) DO UPDATE SET last_number = stock_adjustment_counters.last_number + 1
            RETURNING last_number
            """,
            new { branchId },
            cancellationToken);

    /// <inheritdoc />
    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) => db.StockAdjustments.AnyAsync(adjustment => adjustment.Id == id, cancellationToken);

    /// <inheritdoc />
    Task<AdjustmentReason?> IAdjustmentReasonRepository.GetAsync(string code, CancellationToken cancellationToken) =>
        db.AdjustmentReasons.AsNoTracking().SingleOrDefaultAsync(reason => reason.Code == code, cancellationToken);

    /// <inheritdoc />
    Task<StockDiscrepancy?> IStockDiscrepancyRepository.GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.StockDiscrepancies.SingleOrDefaultAsync(discrepancy => discrepancy.Id == id, cancellationToken);

    /// <inheritdoc />
    Task<StockAlert?> IStockAlertRepository.GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.StockAlerts.SingleOrDefaultAsync(alert => alert.Id == id, cancellationToken);

    // Settings

    /// <inheritdoc />
    public async Task<InventorySettings> GetAsync(CancellationToken cancellationToken) =>
        await db.InventorySettings.AsNoTracking().SingleOrDefaultAsync(settings => settings.Id == 1, cancellationToken) ?? InventorySettings.Defaults();

    /// <inheritdoc />
    public async Task<bool> SaveAsync(InventorySettings settings, int expectedVersion, CancellationToken cancellationToken)
    {
        var rows = expectedVersion == 0
            ? await session.ExecuteAsync(
                """
                INSERT INTO inventory.inventory_settings (id, adjustment_approval_threshold, created_at, created_by, updated_at, updated_by, version)
                VALUES (1, @threshold, @at, @by, @at, @by, 1)
                ON CONFLICT (id) DO NOTHING
                """,
                new { threshold = settings.AdjustmentApprovalThreshold, at = settings.UpdatedAt, by = settings.UpdatedBy },
                cancellationToken)
            : await session.ExecuteAsync(
                """
                UPDATE inventory.inventory_settings
                SET adjustment_approval_threshold = @threshold, updated_at = @at, updated_by = @by, version = version + 1
                WHERE id = 1 AND version = @expectedVersion
                """,
                new { threshold = settings.AdjustmentApprovalThreshold, at = settings.UpdatedAt, by = settings.UpdatedBy, expectedVersion },
                cancellationToken);
        return rows == 1;
    }
}
