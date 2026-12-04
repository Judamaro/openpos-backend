// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure.Queries;

/// <summary>Dapper reads of the purchase orders. Variant data (SKU, name) comes from <see cref="ICatalogReader"/>.</summary>
/// <param name="session">The shared database session (Dapper).</param>
/// <param name="catalog">Reads variant data from the Catalog module.</param>
internal sealed class PurchaseOrderQueries(IDbSession session, ICatalogReader catalog) : IPurchaseOrderQueries
{
    /// <summary>The sorts of <c>GET /purchase-orders</c>: by number (default, newest first), creation time or subtotal.</summary>
    public static readonly SortDefinition<OrderRow> OrderSort = new(
        [new("created_at", "created_at", SortType.Timestamp, row => row.CreatedAt), new("subtotal", "subtotal", SortType.Decimal, row => row.Subtotal)],
        new("number", "number", SortType.Integer, row => row.Number),
        "-number");

    private const string OrderSql =
        """
        SELECT id, number, supplier_id, branch_id, status, expected_at, note, currency, subtotal, approved_by, approved_at, closed_by, closed_at,
               cancelled_at, created_by, created_at, version
        FROM purchasing.purchase_orders
        """;

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static DateTimeOffset? Utc(DateTime? value) => value is { } moment ? Utc(moment) : null;

    /// <inheritdoc />
    public async Task<PurchaseOrderDto?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var rows = (await session.QueryAsync<OrderRow>($"{OrderSql} WHERE id = @id", new { id }, cancellationToken)).ToList();
        return rows.Count == 0 ? null : (await ToDtosAsync(rows, cancellationToken))[0];
    }

    /// <inheritdoc />
    public async Task<Result<CursorPage<PurchaseOrderDto>>> ListAsync(Guid? supplierId, Guid? branchId, string? status, int limit, string? cursor, string? sort, CancellationToken cancellationToken)
    {
        Result<SortPlan<OrderRow>> planned = OrderSort.Prepare(sort, cursor);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var plan = planned.Value;
        var parameters = new DynamicParameters(new { supplierId, branchId, status, take = limit + 1 });
        parameters.AddDynamicParams(plan.Keyset.Parameters);
        var rows = (await session.QueryAsync<OrderRow>(
            $"""
            {OrderSql}
            WHERE (@supplierId::uuid IS NULL OR supplier_id = @supplierId)
              AND (@branchId::uuid IS NULL OR branch_id = @branchId)
              AND (@status::text IS NULL OR status = @status)
              AND {plan.Keyset.Sql}
            ORDER BY {plan.OrderBy}
            LIMIT @take
            """,
            parameters,
            cancellationToken)).ToList();
        var page = rows.Take(limit).ToList();
        var next = rows.Count > limit ? plan.EncodeCursor(page[^1]) : null;
        return new CursorPage<PurchaseOrderDto>(await ToDtosAsync(page, cancellationToken), next);
    }

    private async Task<IReadOnlyList<PurchaseOrderDto>> ToDtosAsync(List<OrderRow> rows, CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var ids = rows.Select(row => row.Id).ToArray();
        var lines = (await session.QueryAsync<OrderLineRow>(
            """
            SELECT id, purchase_order_id, line_no, variant_id, quantity_ordered, unit_cost, quantity_received
            FROM purchasing.purchase_order_lines WHERE purchase_order_id = ANY(@ids) ORDER BY purchase_order_id, line_no
            """,
            new { ids },
            cancellationToken)).ToList();
        var variants = await catalog.GetVariantsAsync([.. lines.Select(line => line.VariantId).Distinct()], cancellationToken);

        return
        [
            .. rows.Select(row => new PurchaseOrderDto(
                row.Id,
                row.Number,
                PurchaseOrder.Format(row.Number),
                row.SupplierId,
                row.BranchId,
                row.Status,
                row.ExpectedAt is { } expected ? DateOnly.FromDateTime(expected) : null,
                row.Note,
                row.Currency,
                row.Subtotal,
                row.ApprovedBy,
                Utc(row.ApprovedAt),
                row.ClosedBy,
                Utc(row.ClosedAt),
                Utc(row.CancelledAt),
                row.CreatedBy,
                Utc(row.CreatedAt),
                row.Version,
                [.. lines.Where(line => line.PurchaseOrderId == row.Id).Select(line => new PurchaseOrderLineDto(
                    line.Id,
                    line.LineNo,
                    line.VariantId,
                    variants.GetValueOrDefault(line.VariantId)?.Sku ?? string.Empty,
                    variants.GetValueOrDefault(line.VariantId)?.DisplayName ?? string.Empty,
                    line.QuantityOrdered,
                    line.UnitCost,
                    line.QuantityReceived,
                    Math.Max(0m, line.QuantityOrdered - line.QuantityReceived)))])),
        ];
    }

    internal sealed class OrderRow
    {
        public Guid Id { get; set; }

        public long Number { get; set; }

        public Guid SupplierId { get; set; }

        public Guid BranchId { get; set; }

        public string Status { get; set; } = string.Empty;

        public DateTime? ExpectedAt { get; set; }

        public string? Note { get; set; }

        public string Currency { get; set; } = string.Empty;

        public decimal Subtotal { get; set; }

        public Guid? ApprovedBy { get; set; }

        public DateTime? ApprovedAt { get; set; }

        public Guid? ClosedBy { get; set; }

        public DateTime? ClosedAt { get; set; }

        public DateTime? CancelledAt { get; set; }

        public Guid? CreatedBy { get; set; }

        public DateTime CreatedAt { get; set; }

        public int Version { get; set; }
    }

    private sealed class OrderLineRow
    {
        public Guid Id { get; set; }

        public Guid PurchaseOrderId { get; set; }

        public int LineNo { get; set; }

        public Guid VariantId { get; set; }

        public decimal QuantityOrdered { get; set; }

        public decimal UnitCost { get; set; }

        public decimal QuantityReceived { get; set; }
    }
}
