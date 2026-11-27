// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Inventory.Application.Abstractions;
using OpenPos.Modules.Inventory.Domain;

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Repositories;

/// <summary>Row locks, ledger inserts and the other writes of the module. Everything shares the request transaction.</summary>
internal sealed class InventoryStore(InventoryDbContext db, IDbSession session) :
    IStockLedgerStore,
    IAdjustmentRepository,
    IAdjustmentReasonRepository,
    IStockDiscrepancyRepository,
    IStockAlertRepository,
    IInventorySettingsStore
{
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
            INSERT INTO inventory.stock_levels (branch_id, variant_id, on_hand, reserved, avg_cost, version, updated_at)
            SELECT @branchId, v, 0, 0, 0, 1, now() FROM unnest(@ids) AS v ORDER BY v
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
        return rows.ToDictionary(r => r.VariantId);
    }

    public async Task<IReadOnlyDictionary<Guid, StockAlert>> GetActiveAlertsAsync(Guid branchId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken)
    {
        var ids = variantIds.ToArray();
        var alerts = await db.StockAlerts.Where(a => a.BranchId == branchId && a.Status == AlertStatus.Active && ids.Contains(a.VariantId)).ToListAsync(cancellationToken);
        return alerts.ToDictionary(a => a.VariantId);
    }

    public async Task<IReadOnlyList<StockMovement>> GetMovementsBySourceAsync(string sourceType, Guid sourceId, CancellationToken cancellationToken) =>
        await db.StockMovements.AsNoTracking()
            .Where(m => m.SourceType == sourceType && m.SourceId == sourceId)
            .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlySet<Guid>> VariantsWithMovementsAsync(Guid branchId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken)
    {
        var ids = variantIds.ToArray();
        var used = await session.QueryAsync<Guid>(
            "SELECT DISTINCT variant_id FROM inventory.stock_movements WHERE branch_id = @branchId AND variant_id = ANY(@ids)",
            new { branchId, ids },
            cancellationToken);
        return used.ToHashSet();
    }

    public void Add(StockMovement movement) => db.StockMovements.Add(movement);

    public void Add(StockAlert alert) => db.StockAlerts.Add(alert);

    public void Add(StockDiscrepancy discrepancy) => db.StockDiscrepancies.Add(discrepancy);

    public Task<int> ResolveDiscrepanciesOfSaleAsync(Guid saleId, Guid? resolvedBy, string note, DateTimeOffset now, CancellationToken cancellationToken) =>
        session.ExecuteAsync(
            """
            UPDATE inventory.stock_discrepancies
            SET status = 'RESOLVED', resolved_by = @resolvedBy, resolved_at = @now, resolution_note = @note, version = version + 1, updated_at = @now
            WHERE sale_id = @saleId AND status = 'OPEN'
            """,
            new { saleId, resolvedBy, now, note },
            cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public void DiscardChanges() => db.ChangeTracker.Clear();

    // Adjustments

    public void Add(StockAdjustment adjustment) => db.StockAdjustments.Add(adjustment);

    public Task<StockAdjustment?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.StockAdjustments.Include(a => a.Lines).SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<long> NextNumberAsync(Guid branchId, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<long>(
            """
            INSERT INTO inventory.stock_adjustment_counters (branch_id, last_number) VALUES (@branchId, 1)
            ON CONFLICT (branch_id) DO UPDATE SET last_number = stock_adjustment_counters.last_number + 1
            RETURNING last_number
            """,
            new { branchId },
            cancellationToken);

    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) => db.StockAdjustments.AnyAsync(a => a.Id == id, cancellationToken);

    Task<AdjustmentReason?> IAdjustmentReasonRepository.GetAsync(string code, CancellationToken cancellationToken) =>
        db.AdjustmentReasons.AsNoTracking().SingleOrDefaultAsync(r => r.Code == code, cancellationToken);

    Task<StockDiscrepancy?> IStockDiscrepancyRepository.GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.StockDiscrepancies.SingleOrDefaultAsync(d => d.Id == id, cancellationToken);

    Task<StockAlert?> IStockAlertRepository.GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.StockAlerts.SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    // Settings

    public async Task<InventorySettings> GetAsync(CancellationToken cancellationToken) =>
        await db.InventorySettings.AsNoTracking().SingleOrDefaultAsync(s => s.Id == 1, cancellationToken) ?? InventorySettings.Defaults();

    public async Task SaveAsync(InventorySettings settings, CancellationToken cancellationToken) =>
        await session.ExecuteAsync(
            """
            INSERT INTO inventory.inventory_settings (id, adjustment_approval_threshold, updated_at, updated_by)
            VALUES (1, @threshold, @at, @by)
            ON CONFLICT (id) DO UPDATE SET adjustment_approval_threshold = @threshold, updated_at = @at, updated_by = @by
            """,
            new { threshold = settings.AdjustmentApprovalThreshold, at = settings.UpdatedAt, by = settings.UpdatedBy },
            cancellationToken);
}
