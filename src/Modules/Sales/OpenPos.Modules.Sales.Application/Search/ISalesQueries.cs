// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Search;

/// <summary>Read side of the sales (Dapper in Infrastructure).</summary>
public interface ISalesQueries
{
    /// <summary>Searches the sales that have a ticket (COMPLETED or VOIDED) newest first, with cursor pagination.</summary>
    /// <param name="criteria">The filters.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page, or VALIDATION_FAILED for a bad cursor.</returns>
    Task<Result<CursorPage<SaleSummaryDto>>> SearchAsync(SaleSearchCriteria criteria, CancellationToken cancellationToken);

    /// <summary>The last COMPLETED sale of a cash session (by completion time), or null.</summary>
    /// <param name="cashSessionId">The session.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sale id.</returns>
    Task<Guid?> GetLastCompletedSaleIdAsync(Guid cashSessionId, CancellationToken cancellationToken);
}
