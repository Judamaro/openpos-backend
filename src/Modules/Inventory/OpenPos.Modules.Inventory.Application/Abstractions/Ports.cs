// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Inventory.Domain;

namespace OpenPos.Modules.Inventory.Application.Abstractions;

/// <summary>
/// Persistence port of the stock ledger. Everything runs in the transaction of the shared <c>IDbSession</c>.
/// <see cref="LockLevelsAsync"/> is the only entry point to the stock rows: it holds their locks until the transaction ends.
/// </summary>
public interface IStockLedgerStore
{
    /// <summary>
    /// Creates the missing rows (<c>INSERT ... ON CONFLICT DO NOTHING</c>, ascending variant id) and loads the rows with
    /// <c>SELECT ... FOR UPDATE ORDER BY variant_id</c>, tracked for update. The result has one entry per requested variant.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, StockLevel>> LockLevelsAsync(Guid branchId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken);

    /// <summary>The ACTIVE alerts of the variants in the branch (tracked).</summary>
    Task<IReadOnlyDictionary<Guid, StockAlert>> GetActiveAlertsAsync(Guid branchId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken);

    /// <summary>Movements of a source (e.g. <c>SALE</c> and the sale id), oldest first, not tracked.</summary>
    Task<IReadOnlyList<StockMovement>> GetMovementsBySourceAsync(string sourceType, Guid sourceId, CancellationToken cancellationToken);

    /// <summary>The variants of the branch that already have any movement (INITIAL is only allowed for the others).</summary>
    Task<IReadOnlySet<Guid>> VariantsWithMovementsAsync(Guid branchId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken);

    void Add(StockMovement movement);

    void Add(StockAlert alert);

    void Add(StockDiscrepancy discrepancy);

    /// <summary>Resolves the OPEN discrepancies of a sale that was voided; returns how many.</summary>
    Task<int> ResolveDiscrepanciesOfSaleAsync(Guid saleId, Guid? resolvedBy, string note, DateTimeOffset now, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Forgets every tracked change (a rejected posting must not leak into a later save of the same scope).</summary>
    void DiscardChanges();
}

public interface IAdjustmentRepository
{
    void Add(StockAdjustment adjustment);

    /// <summary>The adjustment with its lines (tracked), or null.</summary>
    Task<StockAdjustment?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Next consecutive number of the branch (row-locked counter: gap-free because it shares the transaction).</summary>
    Task<long> NextNumberAsync(Guid branchId, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken);
}

public interface IAdjustmentReasonRepository
{
    Task<AdjustmentReason?> GetAsync(string code, CancellationToken cancellationToken);
}

public interface IStockDiscrepancyRepository
{
    Task<StockDiscrepancy?> GetAsync(Guid id, CancellationToken cancellationToken);
}

public interface IStockAlertRepository
{
    Task<StockAlert?> GetAsync(Guid id, CancellationToken cancellationToken);
}

public interface IInventorySettingsStore
{
    /// <summary>The stored settings or the defaults when the row does not exist.</summary>
    Task<InventorySettings> GetAsync(CancellationToken cancellationToken);

    Task SaveAsync(InventorySettings settings, CancellationToken cancellationToken);
}

/// <summary>Read side (Dapper): list and detail projections, enriched with variant data from the Catalog contract.</summary>
public interface IInventoryQueries
{
    /// <summary>Stock rows of a branch ordered by variant id; with <c>LowOnly</c> only those at or below their effective threshold.</summary>
    Task<OpenPos.Application.Abstractions.Pagination.CursorPage<Stock.StockLevelDto>> ListStockAsync(Stock.StockListFilter filter, CancellationToken cancellationToken);

    Task<Stock.StockLevelDto?> GetLevelAsync(Guid branchId, Guid variantId, CancellationToken cancellationToken);

    /// <summary>Movements of a variant in a branch, newest first.</summary>
    Task<OpenPos.Application.Abstractions.Pagination.CursorPage<Stock.StockMovementDto>> ListMovementsAsync(Guid branchId, Guid variantId, int limit, string? cursor, CancellationToken cancellationToken);

    Task<Adjustments.StockAdjustmentDto?> GetAdjustmentAsync(Guid id, CancellationToken cancellationToken);

    Task<OpenPos.Application.Abstractions.Pagination.CursorPage<Adjustments.StockAdjustmentDto>> ListAdjustmentsAsync(Guid branchId, string? status, int limit, string? cursor, CancellationToken cancellationToken);

    Task<IReadOnlyList<Adjustments.AdjustmentReasonDto>> ListReasonsAsync(CancellationToken cancellationToken);

    Task<OpenPos.Application.Abstractions.Pagination.CursorPage<Stock.StockAlertDto>> ListAlertsAsync(Guid? branchId, string? status, int limit, string? cursor, CancellationToken cancellationToken);

    Task<Stock.StockAlertDto?> GetAlertAsync(Guid id, CancellationToken cancellationToken);

    Task<OpenPos.Application.Abstractions.Pagination.CursorPage<Stock.StockDiscrepancyDto>> ListDiscrepanciesAsync(Guid? branchId, string? status, int limit, string? cursor, CancellationToken cancellationToken);

    Task<Stock.StockDiscrepancyDto?> GetDiscrepancyAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Variants at or below their threshold with the average daily units sold in the last 30 days (INV-03 RN-5).</summary>
    Task<IReadOnlyList<Stock.ReorderSuggestionDto>> ReorderSuggestionsAsync(Guid branchId, CancellationToken cancellationToken);
}
