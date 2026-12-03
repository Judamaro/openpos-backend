// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.History;

/// <summary>
/// Handlers of the history and the stats of a customer (CLI-02). The list comes from Sales through <see cref="ICustomerSalesQuery"/>; the lines
/// are loaded and returned only for callers with <c>customers.history.read</c> (RN-4).
/// </summary>
/// <param name="customers">The customers.</param>
/// <param name="stats">The stored metrics.</param>
/// <param name="sales">The Sales contract.</param>
/// <param name="permissions">The permissions of the caller.</param>
internal sealed class CustomerHistoryHandlers(
    ICustomerRepository customers,
    ICustomerStatsReader stats,
    ICustomerSalesQuery sales,
    IPermissionEvaluator permissions) :
    IQueryHandler<GetCustomerStatsQuery, CustomerStatsDto>,
    IQueryHandler<ListCustomerSalesQuery, CustomerSalesPageDto>
{
    /// <inheritdoc />
    public async Task<Result<CustomerStatsDto>> Handle(GetCustomerStatsQuery query, CancellationToken cancellationToken)
    {
        if (!await customers.ExistsAsync(query.CustomerId, cancellationToken))
        {
            return CustomerErrors.NotFound();
        }

        var view = await stats.GetAsync(query.CustomerId, cancellationToken);
        return view is null
            ? new CustomerStatsDto(query.CustomerId, 0, 0m, 0m, null, null, [], null)
            : new CustomerStatsDto(
                query.CustomerId,
                view.PurchasesCount,
                view.TotalSpent,
                view.AvgTicket,
                view.LastPurchaseAt,
                view.Currency,
                [.. view.TopProducts.Select(product => new TopProductDto(product.VariantId, product.Sku, product.Name, product.Units))],
                view.UpdatedAt);
    }

    /// <inheritdoc />
    public async Task<Result<CustomerSalesPageDto>> Handle(ListCustomerSalesQuery query, CancellationToken cancellationToken)
    {
        if (!await customers.ExistsAsync(query.CustomerId, cancellationToken))
        {
            return CustomerErrors.NotFound();
        }

        if (query.From is { } from && query.To is { } to && to < from)
        {
            return Error.Validation("to", "must not be before from", "invalid_range");
        }

        var detailed = permissions.Has(PermissionCodes.CustomersHistoryRead);
        Result<CustomerSalesPage> page = await sales.ListAsync(
            new CustomerSalesCriteria(query.CustomerId, query.From, query.To, query.Cursor, query.Limit, detailed, query.Sort),
            cancellationToken);
        if (page.IsFailure)
        {
            return page.Error;
        }

        return new CustomerSalesPageDto(
            [
                .. page.Value.Items.Select(sale => new CustomerSaleDto(
                    sale.SaleId,
                    sale.TicketNumber,
                    sale.Status,
                    sale.Status == "VOIDED",
                    sale.Total,
                    sale.Currency,
                    sale.CompletedAt,
                    sale.VoidedAt,
                    detailed ? sale.BranchId : null,
                    detailed ? sale.CashierId : null,
                    detailed ? [.. (sale.Lines ?? []).Select(line => new CustomerSaleLineDto(line.VariantId, line.Sku, line.Name, line.Quantity, line.UnitPrice, line.Total))] : null)),
            ],
            page.Value.NextCursor);
    }
}
