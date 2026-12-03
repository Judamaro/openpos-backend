// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Queries;

/// <summary>Dapper reads of the stock transfers. Variant data (SKU, name) comes from <see cref="ICatalogReader"/>.</summary>
/// <param name="session">The shared database session (Dapper).</param>
/// <param name="catalog">Reads variant data from the Catalog module.</param>
internal sealed class StockTransferQueries(IDbSession session, ICatalogReader catalog) : IStockTransferQueries
{
    /// <summary>The sorts of <c>GET /stock-transfers</c>: by number (default, newest first) or creation time.</summary>
    public static readonly SortDefinition<TransferRow> TransferSort = new(
        [new("created_at", "created_at", SortType.Timestamp, row => row.CreatedAt)],
        new("number", "number", SortType.Integer, row => row.Number),
        "-number");

    private const string TransferSql =
        """
        SELECT id, number, from_branch_id, to_branch_id, status, note, has_discrepancy, created_by, created_at, dispatched_by, dispatched_at,
               received_by, received_at, cancelled_at, version
        FROM inventory.stock_transfers
        """;

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static DateTimeOffset? Utc(DateTime? value) => value is { } moment ? Utc(moment) : null;

    /// <inheritdoc />
    public async Task<StockTransferDto?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var rows = (await session.QueryAsync<TransferRow>($"{TransferSql} WHERE id = @id", new { id }, cancellationToken)).ToList();
        return rows.Count == 0 ? null : (await ToDtosAsync(rows, cancellationToken))[0];
    }

    /// <inheritdoc />
    public async Task<Result<CursorPage<StockTransferDto>>> ListAsync(Guid? branchId, string? direction, string? status, int limit, string? cursor, string? sort, CancellationToken cancellationToken)
    {
        Result<SortPlan<TransferRow>> planned = TransferSort.Prepare(sort, cursor);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var plan = planned.Value;
        var parameters = new DynamicParameters(new { branchId, direction, status, take = limit + 1 });
        parameters.AddDynamicParams(plan.Keyset.Parameters);
        var rows = (await session.QueryAsync<TransferRow>(
            $"""
            {TransferSql}
            WHERE (@branchId::uuid IS NULL
                   OR (@direction::text = 'IN' AND to_branch_id = @branchId)
                   OR (@direction::text = 'OUT' AND from_branch_id = @branchId)
                   OR (@direction::text IS NULL AND (to_branch_id = @branchId OR from_branch_id = @branchId)))
              AND (@status::text IS NULL OR status = @status)
              AND {plan.Keyset.Sql}
            ORDER BY {plan.OrderBy}
            LIMIT @take
            """,
            parameters,
            cancellationToken)).ToList();
        var page = rows.Take(limit).ToList();
        var next = rows.Count > limit ? plan.EncodeCursor(page[^1]) : null;
        return new CursorPage<StockTransferDto>(await ToDtosAsync(page, cancellationToken), next);
    }

    private async Task<IReadOnlyList<StockTransferDto>> ToDtosAsync(List<TransferRow> rows, CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var ids = rows.Select(row => row.Id).ToArray();
        var lines = (await session.QueryAsync<TransferLineRow>(
            """
            SELECT id, transfer_id, line_no, variant_id, quantity_sent, unit_cost, quantity_received, quantity_short
            FROM inventory.stock_transfer_lines WHERE transfer_id = ANY(@ids) ORDER BY transfer_id, line_no
            """,
            new { ids },
            cancellationToken)).ToList();
        var variants = await catalog.GetVariantsAsync([.. lines.Select(line => line.VariantId).Distinct()], cancellationToken);

        return
        [
            .. rows.Select(row => new StockTransferDto(
                row.Id,
                row.Number,
                StockTransfer.Format(row.Number),
                row.FromBranchId,
                row.ToBranchId,
                row.Status,
                row.Note,
                row.HasDiscrepancy,
                row.CreatedBy,
                Utc(row.CreatedAt),
                row.DispatchedBy,
                Utc(row.DispatchedAt),
                row.ReceivedBy,
                Utc(row.ReceivedAt),
                Utc(row.CancelledAt),
                row.Version,
                [.. lines.Where(line => line.TransferId == row.Id).Select(line => new StockTransferLineDto(
                    line.Id,
                    line.LineNo,
                    line.VariantId,
                    variants.GetValueOrDefault(line.VariantId)?.Sku ?? string.Empty,
                    variants.GetValueOrDefault(line.VariantId)?.DisplayName ?? string.Empty,
                    line.QuantitySent,
                    line.UnitCost,
                    line.QuantityReceived,
                    line.QuantityShort))])),
        ];
    }

    internal sealed class TransferRow
    {
        public Guid Id { get; set; }

        public long Number { get; set; }

        public Guid FromBranchId { get; set; }

        public Guid ToBranchId { get; set; }

        public string Status { get; set; } = string.Empty;

        public string? Note { get; set; }

        public bool HasDiscrepancy { get; set; }

        public Guid? CreatedBy { get; set; }

        public DateTime CreatedAt { get; set; }

        public Guid? DispatchedBy { get; set; }

        public DateTime? DispatchedAt { get; set; }

        public Guid? ReceivedBy { get; set; }

        public DateTime? ReceivedAt { get; set; }

        public DateTime? CancelledAt { get; set; }

        public int Version { get; set; }
    }

    private sealed class TransferLineRow
    {
        public Guid Id { get; set; }

        public Guid TransferId { get; set; }

        public int LineNo { get; set; }

        public Guid VariantId { get; set; }

        public decimal QuantitySent { get; set; }

        public decimal? UnitCost { get; set; }

        public decimal? QuantityReceived { get; set; }

        public decimal? QuantityShort { get; set; }
    }
}
