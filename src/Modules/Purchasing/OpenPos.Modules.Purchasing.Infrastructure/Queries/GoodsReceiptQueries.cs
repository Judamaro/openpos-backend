// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure.Queries;

/// <summary>Dapper reads of the goods receipts. Variant data (SKU, name) comes from <see cref="ICatalogReader"/>.</summary>
/// <param name="session">The shared database session (Dapper).</param>
/// <param name="catalog">Reads variant data from the Catalog module.</param>
internal sealed class GoodsReceiptQueries(IDbSession session, ICatalogReader catalog) : IGoodsReceiptQueries
{
    /// <summary>The sorts of <c>GET /goods-receipts</c>: by number (default, newest first), creation time or the instant the goods arrived.</summary>
    public static readonly SortDefinition<ReceiptRow> ReceiptSort = new(
        [new("created_at", "created_at", SortType.Timestamp, row => row.CreatedAt), new("received_at", "received_at", SortType.Timestamp, row => row.ReceivedAt)],
        new("number", "number", SortType.Integer, row => row.Number),
        "-number");

    private const string ReceiptSql =
        """
        SELECT id, number, supplier_id, branch_id, purchase_order_id, status, supplier_invoice_number, received_at, note, total, posted_by, posted_at,
               authorized_by, cancelled_at, created_by, created_at, version
        FROM purchasing.goods_receipts
        """;

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static DateTimeOffset? Utc(DateTime? value) => value is { } moment ? Utc(moment) : null;

    /// <inheritdoc />
    public async Task<GoodsReceiptDto?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var rows = (await session.QueryAsync<ReceiptRow>($"{ReceiptSql} WHERE id = @id", new { id }, cancellationToken)).ToList();
        return rows.Count == 0 ? null : (await ToDtosAsync(rows, cancellationToken))[0];
    }

    /// <inheritdoc />
    public async Task<Result<CursorPage<GoodsReceiptDto>>> ListAsync(Guid? supplierId, Guid? purchaseOrderId, string? status, int limit, string? cursor, string? sort, CancellationToken cancellationToken)
    {
        Result<SortPlan<ReceiptRow>> planned = ReceiptSort.Prepare(sort, cursor);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var plan = planned.Value;
        var parameters = new DynamicParameters(new { supplierId, purchaseOrderId, status, take = limit + 1 });
        parameters.AddDynamicParams(plan.Keyset.Parameters);
        var rows = (await session.QueryAsync<ReceiptRow>(
            $"""
            {ReceiptSql}
            WHERE (@supplierId::uuid IS NULL OR supplier_id = @supplierId)
              AND (@purchaseOrderId::uuid IS NULL OR purchase_order_id = @purchaseOrderId)
              AND (@status::text IS NULL OR status = @status)
              AND {plan.Keyset.Sql}
            ORDER BY {plan.OrderBy}
            LIMIT @take
            """,
            parameters,
            cancellationToken)).ToList();
        var page = rows.Take(limit).ToList();
        var next = rows.Count > limit ? plan.EncodeCursor(page[^1]) : null;
        return new CursorPage<GoodsReceiptDto>(await ToDtosAsync(page, cancellationToken), next);
    }

    private async Task<IReadOnlyList<GoodsReceiptDto>> ToDtosAsync(List<ReceiptRow> rows, CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var ids = rows.Select(row => row.Id).ToArray();
        var lines = (await session.QueryAsync<ReceiptLineRow>(
            """
            SELECT id, goods_receipt_id, line_no, po_line_id, variant_id, quantity, unit_cost
            FROM purchasing.goods_receipt_lines WHERE goods_receipt_id = ANY(@ids) ORDER BY goods_receipt_id, line_no
            """,
            new { ids },
            cancellationToken)).ToList();
        var variants = await catalog.GetVariantsAsync([.. lines.Select(line => line.VariantId).Distinct()], cancellationToken);

        return
        [
            .. rows.Select(row => new GoodsReceiptDto(
                row.Id,
                row.Number,
                GoodsReceipt.Format(row.Number),
                row.SupplierId,
                row.BranchId,
                row.PurchaseOrderId,
                row.Status,
                row.SupplierInvoiceNumber,
                Utc(row.ReceivedAt),
                row.Note,
                row.Total,
                row.PostedBy,
                Utc(row.PostedAt),
                row.AuthorizedBy,
                Utc(row.CancelledAt),
                row.CreatedBy,
                Utc(row.CreatedAt),
                row.Version,
                [.. lines.Where(line => line.GoodsReceiptId == row.Id).Select(line => new GoodsReceiptLineDto(
                    line.Id,
                    line.LineNo,
                    line.PoLineId,
                    line.VariantId,
                    variants.GetValueOrDefault(line.VariantId)?.Sku ?? string.Empty,
                    variants.GetValueOrDefault(line.VariantId)?.DisplayName ?? string.Empty,
                    line.Quantity,
                    line.UnitCost))])),
        ];
    }

    internal sealed class ReceiptRow
    {
        public Guid Id { get; set; }

        public long Number { get; set; }

        public Guid SupplierId { get; set; }

        public Guid BranchId { get; set; }

        public Guid? PurchaseOrderId { get; set; }

        public string Status { get; set; } = string.Empty;

        public string? SupplierInvoiceNumber { get; set; }

        public DateTime ReceivedAt { get; set; }

        public string? Note { get; set; }

        public decimal Total { get; set; }

        public Guid? PostedBy { get; set; }

        public DateTime? PostedAt { get; set; }

        public Guid? AuthorizedBy { get; set; }

        public DateTime? CancelledAt { get; set; }

        public Guid? CreatedBy { get; set; }

        public DateTime CreatedAt { get; set; }

        public int Version { get; set; }
    }

    private sealed class ReceiptLineRow
    {
        public Guid Id { get; set; }

        public Guid GoodsReceiptId { get; set; }

        public int LineNo { get; set; }

        public Guid? PoLineId { get; set; }

        public Guid VariantId { get; set; }

        public decimal Quantity { get; set; }

        public decimal UnitCost { get; set; }
    }
}
