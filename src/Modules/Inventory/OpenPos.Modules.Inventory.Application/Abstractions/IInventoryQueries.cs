// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Abstractions;

/// <summary>Read side (Dapper): list and detail projections, enriched with variant data from the Catalog contract.</summary>
public interface IInventoryQueries
{
    /// <summary>Stock rows of a branch ordered by variant id unless the filter has a sort; with <c>LowOnly</c> only those at or below their effective threshold.</summary>
    /// <param name="filter">Branch, filters and paging.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of stock levels, or <c>VALIDATION_FAILED</c> for an invalid <c>sort</c> or <c>cursor</c>.</returns>
    Task<Result<CursorPage<StockLevelDto>>> ListStockAsync(StockListFilter filter, CancellationToken cancellationToken);

    /// <summary>The stock level of one variant in a branch.</summary>
    /// <param name="branchId">The branch.</param>
    /// <param name="variantId">The variant.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The level, or null when the variant has no stock row.</returns>
    Task<StockLevelDto?> GetLevelAsync(Guid branchId, Guid variantId, CancellationToken cancellationToken);

    /// <summary>Movements of a variant in a branch, newest first.</summary>
    /// <param name="branchId">The branch.</param>
    /// <param name="variantId">The variant.</param>
    /// <param name="limit">Page size.</param>
    /// <param name="cursor">Opaque cursor of the previous page.</param>
    /// <param name="sort">Sort of the endpoint (see its <c>sort</c> parameter), or null for the default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of movements, or <c>VALIDATION_FAILED</c> for an invalid <c>sort</c> or <c>cursor</c>.</returns>
    Task<Result<CursorPage<StockMovementDto>>> ListMovementsAsync(Guid branchId, Guid variantId, int limit, string? cursor, string? sort, CancellationToken cancellationToken);

    /// <summary>An adjustment with its lines.</summary>
    /// <param name="id">Identifier of the adjustment.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The adjustment, or null when it does not exist.</returns>
    Task<StockAdjustmentDto?> GetAdjustmentAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Adjustments of a branch, newest first.</summary>
    /// <param name="branchId">The branch.</param>
    /// <param name="status">Optional status filter.</param>
    /// <param name="limit">Page size.</param>
    /// <param name="cursor">Opaque cursor of the previous page.</param>
    /// <param name="sort">Sort of the endpoint (see its <c>sort</c> parameter), or null for the default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of adjustments, or <c>VALIDATION_FAILED</c> for an invalid <c>sort</c> or <c>cursor</c>.</returns>
    Task<Result<CursorPage<StockAdjustmentDto>>> ListAdjustmentsAsync(Guid branchId, string? status, int limit, string? cursor, string? sort, CancellationToken cancellationToken);

    /// <summary>The reasons of the adjustment catalog.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The reasons in catalog order.</returns>
    Task<IReadOnlyList<AdjustmentReasonDto>> ListReasonsAsync(CancellationToken cancellationToken);

    /// <summary>Low-stock alerts, newest first.</summary>
    /// <param name="branchId">Optional branch filter.</param>
    /// <param name="status">Optional status filter.</param>
    /// <param name="limit">Page size.</param>
    /// <param name="cursor">Opaque cursor of the previous page.</param>
    /// <param name="sort">Sort of the endpoint (see its <c>sort</c> parameter), or null for the default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of alerts, or <c>VALIDATION_FAILED</c> for an invalid <c>sort</c> or <c>cursor</c>.</returns>
    Task<Result<CursorPage<StockAlertDto>>> ListAlertsAsync(Guid? branchId, string? status, int limit, string? cursor, string? sort, CancellationToken cancellationToken);

    /// <summary>One low-stock alert.</summary>
    /// <param name="id">Identifier of the alert.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The alert, or null when it does not exist.</returns>
    Task<StockAlertDto?> GetAlertAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Stock discrepancies, newest first.</summary>
    /// <param name="branchId">Optional branch filter.</param>
    /// <param name="status">Optional status filter.</param>
    /// <param name="limit">Page size.</param>
    /// <param name="cursor">Opaque cursor of the previous page.</param>
    /// <param name="sort">Sort of the endpoint (see its <c>sort</c> parameter), or null for the default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of discrepancies, or <c>VALIDATION_FAILED</c> for an invalid <c>sort</c> or <c>cursor</c>.</returns>
    Task<Result<CursorPage<StockDiscrepancyDto>>> ListDiscrepanciesAsync(Guid? branchId, string? status, int limit, string? cursor, string? sort, CancellationToken cancellationToken);

    /// <summary>One stock discrepancy.</summary>
    /// <param name="id">Identifier of the discrepancy.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The discrepancy, or null when it does not exist.</returns>
    Task<StockDiscrepancyDto?> GetDiscrepancyAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Variants at or below their threshold with the average daily units sold in the last 30 days (INV-03 RN-5).</summary>
    /// <param name="branchId">The branch.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The suggestions, fewest days of cover first.</returns>
    Task<IReadOnlyList<ReorderSuggestionDto>> ReorderSuggestionsAsync(Guid branchId, CancellationToken cancellationToken);
}
