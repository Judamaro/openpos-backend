// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Services;

/// <summary>Dapper implementation of <see cref="ICustomerSalesQuery"/>: keyset pagination on <c>sales(customer_id, completed_at DESC)</c>.</summary>
/// <param name="session">The session.</param>
/// <param name="reader">The batched sale reader.</param>
internal sealed class CustomerSalesQuery(IDbSession session, SaleFactReader reader) : ICustomerSalesQuery
{
    private static readonly SortDefinition<Row> Sort = new(
        [
            new("completed_at", "s.completed_at", SortType.Timestamp, row => row.CompletedAt!.Value),
            new("total", "s.total", SortType.Decimal, row => row.Total),
            new("ticket_number", "s.ticket_number", SortType.Text, row => row.TicketNumber!),
        ],
        new("id", "s.id", SortType.Guid, row => row.Id),
        CustomerSalesSort.Default);

    /// <inheritdoc />
    public async Task<Result<CustomerSalesPage>> ListAsync(CustomerSalesCriteria criteria, CancellationToken cancellationToken = default)
    {
        var limit = PageLimits.Normalize(criteria.Limit);
        Result<SortPlan<Row>> planned = Sort.Prepare(criteria.Sort, criteria.Cursor);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var plan = planned.Value;
        var parameters = new DynamicParameters(new { customerId = criteria.CustomerId, from = criteria.From?.UtcDateTime, to = criteria.To?.UtcDateTime, take = limit + 1 });
        parameters.AddDynamicParams(plan.Keyset.Parameters);

        var rows = (await session.QueryAsync<Row>(
            $"""
            SELECT s.id, s.ticket_number, s.status, s.total, s.currency, s.branch_id, s.cashier_id, s.completed_at, s.voided_at
              FROM sales.sales s
             WHERE s.customer_id = @customerId
               AND s.status IN ('COMPLETED', 'VOIDED', 'VOID_PENDING_FISCAL', 'PARTIALLY_PAID')
               AND s.completed_at IS NOT NULL
               AND (@from::timestamptz IS NULL OR s.completed_at >= @from)
               AND (@to::timestamptz IS NULL OR s.completed_at < @to)
               AND {plan.Keyset.Sql}
             ORDER BY {plan.OrderBy}
             LIMIT @take
            """,
            parameters,
            cancellationToken)).ToList();

        var page = rows.Take(limit).ToList();
        var lines = criteria.IncludeLines && page.Count > 0 ? await LoadLinesAsync(page.Select(row => row.Id).ToArray(), cancellationToken) : null;
        var next = rows.Count > limit && page.Count > 0
            ? plan.EncodeCursor(page[^1])
            : null;
        return new CustomerSalesPage(
            [
                .. page.Select(row => new CustomerSaleEntry(
                    row.Id,
                    row.TicketNumber,
                    row.Status == "VOID_PENDING_FISCAL" ? "VOIDED" : row.Status,
                    row.Total,
                    row.Currency,
                    row.BranchId,
                    row.CashierId,
                    row.CompletedAt is { } completed ? Utc(completed) : null,
                    row.VoidedAt is { } voided ? Utc(voided) : null,
                    lines is null ? null : lines[row.Id].ToList())),
            ],
            next);
    }

    /// <inheritdoc />
    public async Task<DateTimeOffset?> GetLastPurchaseAtAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        var last = await session.ExecuteScalarAsync<DateTime?>(
            "SELECT max(completed_at) FROM sales.sales WHERE customer_id = @customerId AND status = 'COMPLETED'",
            new { customerId },
            cancellationToken);
        return last is { } value ? Utc(value) : null;
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<CustomerPurchase> StreamPurchasesAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var from = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(9000, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await foreach (var sale in reader.StreamAsync("completed_at", from, to, null, cancellationToken))
        {
            if (sale.VoidedAt is not null || sale.CustomerId == Guid.Empty || sale.CustomerId == Customers.Contracts.CustomerIds.ConsumidorFinal)
            {
                continue;
            }

            yield return new CustomerPurchase(
                sale.CustomerId,
                sale.SaleId,
                sale.Lines.Sum(line => line.Total),
                sale.CompletedAt,
                [.. sale.Lines.Where(line => !line.IsModifier).Select(line => new CustomerSaleLine(line.VariantId, line.Sku, line.Name, line.Quantity, line.UnitPrice, line.Total))]);
        }
    }

    private async Task<ILookup<Guid, CustomerSaleLine>> LoadLinesAsync(Guid[] saleIds, CancellationToken cancellationToken) =>
        (await session.QueryAsync<LineRow>(
            """
            SELECT sale_id AS SaleId, variant_id AS VariantId, sku_snapshot AS Sku, name_snapshot AS Name, quantity AS Quantity, unit_price AS UnitPrice, total AS Total
              FROM sales.sale_lines WHERE sale_id = ANY(@saleIds) ORDER BY sale_id, line_no
            """,
            new { saleIds },
            cancellationToken)).ToLookup(row => row.SaleId, row => new CustomerSaleLine(row.VariantId, row.Sku, row.Name, row.Quantity, row.UnitPrice, row.Total));

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc), TimeSpan.Zero);

    private sealed class Row
    {
        public Guid Id { get; set; }

        public string? TicketNumber { get; set; }

        public string Status { get; set; } = string.Empty;

        public decimal Total { get; set; }

        public string Currency { get; set; } = string.Empty;

        public Guid BranchId { get; set; }

        public Guid CashierId { get; set; }

        public DateTime? CompletedAt { get; set; }

        public DateTime? VoidedAt { get; set; }
    }

    private sealed class LineRow
    {
        public Guid SaleId { get; set; }

        public Guid VariantId { get; set; }

        public string Sku { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public decimal Quantity { get; set; }

        public decimal UnitPrice { get; set; }

        public decimal Total { get; set; }
    }
}
