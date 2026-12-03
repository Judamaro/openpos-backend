// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Search;

/// <summary>
/// Runs the search inside the branch of the caller. A cashier without <c>sales.receipt.reprint</c> or <c>reports.sales.read</c> only finds his own
/// sales, except for the PARKED ones: any cashier of the register can resume them (POS-02), so they are listed whoever parked them.
/// </summary>
/// <param name="queries">The read side.</param>
/// <param name="actor">The actor.</param>
/// <param name="permissions">The permissions.</param>
internal sealed class SearchSalesHandler(ISalesQueries queries, ICurrentActor actor, IPermissionEvaluator permissions) : IQueryHandler<SearchSalesQuery, CursorPage<SaleSummaryDto>>
{
    public async Task<Result<CursorPage<SaleSummaryDto>>> Handle(SearchSalesQuery query, CancellationToken cancellationToken)
    {
        var criteria = query.Criteria;
        if (criteria.From is { } from && criteria.To is { } to && to < from)
        {
            return Error.Validation("to", "must not be before from", "invalid");
        }

        var seesAll = permissions.Has(PermissionCodes.SalesReceiptReprint) || permissions.Has(PermissionCodes.ReportsSalesRead);
        var scoped = criteria with
        {
            BranchId = actor.BranchId ?? criteria.BranchId,
            CashierId = seesAll || criteria.Status == SaleStatus.Parked ? criteria.CashierId : actor.UserId,
        };
        return await queries.SearchAsync(scoped, cancellationToken);
    }
}
