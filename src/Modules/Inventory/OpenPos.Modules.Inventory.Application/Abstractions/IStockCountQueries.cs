// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Abstractions;

/// <summary>What to show of the lines of a count.</summary>
/// <param name="CanSeeExpected">Whether the caller may see expected quantities and differences while the count is OPEN (it holds <c>inventory.count.approve</c>).</param>
/// <param name="OnlyDifferences">Keep only the counted lines with a difference.</param>
/// <param name="Limit">Page size.</param>
/// <param name="Cursor">Opaque cursor of the previous page.</param>
/// <param name="Sort">The <c>sort</c> query value, or null for the default.</param>
public sealed record CountLinesFilter(bool CanSeeExpected, bool OnlyDifferences, int Limit, string? Cursor, string? Sort);

/// <summary>Read side of the physical counts (Dapper), enriched with variant data from the Catalog contract.</summary>
public interface IStockCountQueries
{
    /// <summary>A count with one page of its lines. A blind count (OPEN, caller without approval) hides expected quantities and differences.</summary>
    /// <param name="id">Identifier of the count.</param>
    /// <param name="filter">What to show of the lines.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The count, NOT_FOUND, or VALIDATION_FAILED for an invalid sort or cursor.</returns>
    Task<Result<StockCountDto>> GetAsync(Guid id, CountLinesFilter filter, CancellationToken cancellationToken);

    /// <summary>Counts of a branch without lines, newest first.</summary>
    /// <param name="branchId">The branch.</param>
    /// <param name="status">Optional status filter (upper case).</param>
    /// <param name="canSeeExpected">Whether the caller may see the number of lines with a difference of an OPEN count.</param>
    /// <param name="limit">Page size.</param>
    /// <param name="cursor">Opaque cursor of the previous page.</param>
    /// <param name="sort">The <c>sort</c> query value, or null for the default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of counts, or VALIDATION_FAILED for an invalid sort or cursor.</returns>
    Task<Result<CursorPage<StockCountDto>>> ListAsync(Guid branchId, string? status, bool canSeeExpected, int limit, string? cursor, string? sort, CancellationToken cancellationToken);
}
