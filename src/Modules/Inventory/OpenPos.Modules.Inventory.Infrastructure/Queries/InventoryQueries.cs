// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Queries;

/// <summary>
/// Dapper reads of the module. Variant data (SKU, name, threshold) comes from <see cref="ICatalogReader"/>; the stock tables never join
/// catalog tables, so threshold-based filters page through stock rows and filter with the catalog data in memory.
/// </summary>
/// <param name="session">The shared database session (Dapper).</param>
/// <param name="catalog">Reads variant data from the Catalog module.</param>
/// <param name="clock">Source of the current instant.</param>
internal sealed class InventoryQueries(IDbSession session, ICatalogReader catalog, IClock clock) : IInventoryQueries
{
    private const int LowScanBatch = 500;
    private const int LowScanCap = 5000;
    private const int SearchCap = 1000;

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static DateTimeOffset? Utc(DateTime? value) => value is { } moment ? Utc(moment) : null;

    // ---- stock levels ----

    /// <inheritdoc />
    public async Task<CursorPage<StockLevelDto>> ListStockAsync(StockListFilter filter, CancellationToken cancellationToken)
    {
        Guid[]? restrict = null;
        if (!string.IsNullOrWhiteSpace(filter.Query))
        {
            restrict = [.. await catalog.SearchVariantIdsAsync(filter.Query, SearchCap, cancellationToken)];
            if (restrict.Length == 0)
            {
                return CursorPage<StockLevelDto>.Empty;
            }
        }

        var after = CursorCodec.TryDecode<VariantPosition>(filter.Cursor, out var position) ? position.VariantId : Guid.Empty;
        var collected = new List<StockLevelDto>();
        var exhausted = false;

        while (collected.Count <= filter.Limit && !exhausted)
        {
            var take = filter.LowOnly ? LowScanBatch : filter.Limit + 1;
            var rows = (await session.QueryAsync<LevelRow>(
                $"""
                SELECT branch_id, variant_id, on_hand, reserved, avg_cost, low_stock_threshold, updated_at, version
                FROM inventory.stock_levels
                WHERE branch_id = @branchId AND variant_id > @after
                  AND (@restrict::uuid[] IS NULL OR variant_id = ANY(@restrict))
                  {(filter.LowOnly ? "AND (low_stock_threshold IS NULL OR (low_stock_threshold > 0 AND on_hand <= low_stock_threshold))" : string.Empty)}
                ORDER BY variant_id
                LIMIT @take
                """,
                new { branchId = filter.BranchId, after, restrict, take },
                cancellationToken)).ToList();

            exhausted = rows.Count < take;
            if (rows.Count == 0)
            {
                break;
            }

            after = rows[^1].VariantId;
            var variants = await catalog.GetVariantsAsync([.. rows.Select(row => row.VariantId)], cancellationToken);
            foreach (var row in rows)
            {
                var dto = Map(row, variants.GetValueOrDefault(row.VariantId));
                if (!filter.LowOnly || dto.IsLow)
                {
                    collected.Add(dto);
                }
            }
        }

        if (collected.Count > filter.Limit)
        {
            var page = collected.Take(filter.Limit).ToList();
            return new CursorPage<StockLevelDto>(page, CursorCodec.Encode(new VariantPosition(page[^1].VariantId)));
        }

        return new CursorPage<StockLevelDto>(collected, null);
    }

    /// <inheritdoc />
    public async Task<StockLevelDto?> GetLevelAsync(Guid branchId, Guid variantId, CancellationToken cancellationToken)
    {
        var row = await session.QuerySingleOrDefaultAsync<LevelRow>(
            "SELECT branch_id, variant_id, on_hand, reserved, avg_cost, low_stock_threshold, updated_at, version FROM inventory.stock_levels WHERE branch_id = @branchId AND variant_id = @variantId",
            new { branchId, variantId },
            cancellationToken);
        return row is null ? null : Map(row, await catalog.GetVariantAsync(variantId, cancellationToken));
    }

    private static StockLevelDto Map(LevelRow row, SellableVariant? variant)
    {
        var threshold = StockLevel.EffectiveThreshold(row.LowStockThreshold, variant?.LowStockThreshold);
        return new StockLevelDto(
            row.BranchId,
            row.VariantId,
            variant?.Sku ?? string.Empty,
            variant?.DisplayName ?? string.Empty,
            row.OnHand,
            row.Reserved,
            row.OnHand - row.Reserved,
            row.AvgCost,
            threshold,
            row.LowStockThreshold,
            threshold is { } effective && row.OnHand <= effective,
            Utc(row.UpdatedAt),
            row.Version);
    }

    // ---- movements ----

    /// <inheritdoc />
    public async Task<CursorPage<StockMovementDto>> ListMovementsAsync(Guid branchId, Guid variantId, int limit, string? cursor, CancellationToken cancellationToken)
    {
        var has = CursorCodec.TryDecode<MovementPosition>(cursor, out var position);
        var rows = (await session.QueryAsync<MovementRow>(
            """
            SELECT id, branch_id, variant_id, type, quantity, unit_cost, balance_after, source_type, source_id, reason_code, note, created_by, created_at, offline_origin
            FROM inventory.stock_movements
            WHERE branch_id = @branchId AND variant_id = @variantId
              AND (NOT @has OR created_at < @at OR (created_at = @at AND id < @id))
            ORDER BY created_at DESC, id DESC
            LIMIT @take
            """,
            new { branchId, variantId, has, at = has ? position!.At : DateTime.UnixEpoch, id = has ? position!.Id : Guid.Empty, take = limit + 1 },
            cancellationToken)).ToList();

        var page = rows.Take(limit).ToList();
        var next = rows.Count > limit ? CursorCodec.Encode(new MovementPosition(page[^1].CreatedAt, page[^1].Id)) : null;
        return new CursorPage<StockMovementDto>(
            [.. page.Select(row => new StockMovementDto(row.Id, row.BranchId, row.VariantId, row.Type, row.Quantity, row.UnitCost, row.BalanceAfter, row.SourceType, row.SourceId, row.ReasonCode, row.Note, row.CreatedBy, Utc(row.CreatedAt), row.OfflineOrigin))],
            next);
    }

    // ---- adjustments ----

    /// <inheritdoc />
    public async Task<StockAdjustmentDto?> GetAdjustmentAsync(Guid id, CancellationToken cancellationToken)
    {
        var rows = await AdjustmentRowsAsync("WHERE id = @id", new { id }, 1, cancellationToken);
        return rows.Count == 0 ? null : (await ToAdjustmentDtosAsync(rows, cancellationToken))[0];
    }

    /// <inheritdoc />
    public async Task<CursorPage<StockAdjustmentDto>> ListAdjustmentsAsync(Guid branchId, string? status, int limit, string? cursor, CancellationToken cancellationToken)
    {
        var before = CursorCodec.TryDecode<NumberPosition>(cursor, out var position) ? position.Number : long.MaxValue;
        var rows = await AdjustmentRowsAsync(
            "WHERE branch_id = @branchId AND number < @before AND (@status::text IS NULL OR status = @status)",
            new { branchId, before, status = string.IsNullOrWhiteSpace(status) ? null : status.Trim().ToUpperInvariant() },
            limit + 1,
            cancellationToken);
        var page = rows.Take(limit).ToList();
        var next = rows.Count > limit ? CursorCodec.Encode(new NumberPosition(page[^1].Number)) : null;
        return new CursorPage<StockAdjustmentDto>(await ToAdjustmentDtosAsync(page, cancellationToken), next);
    }

    private async Task<List<AdjustmentRow>> AdjustmentRowsAsync(string where, object parameters, int take, CancellationToken cancellationToken)
    {
        var dynamicParameters = new Dapper.DynamicParameters(parameters);
        dynamicParameters.Add("take", take);
        return (await session.QueryAsync<AdjustmentRow>(
            $"""
            SELECT id, branch_id, number, status, reason_code, note, reverses_id, posted_by, posted_at, total_value, created_at, created_by, version
            FROM inventory.stock_adjustments {where} ORDER BY number DESC LIMIT @take
            """,
            dynamicParameters,
            cancellationToken)).ToList();
    }

    private async Task<IReadOnlyList<StockAdjustmentDto>> ToAdjustmentDtosAsync(List<AdjustmentRow> rows, CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var ids = rows.Select(row => row.Id).ToArray();
        var lines = (await session.QueryAsync<AdjustmentLineRow>(
            "SELECT id, adjustment_id, line_no, variant_id, quantity_delta, unit_cost FROM inventory.stock_adjustment_lines WHERE adjustment_id = ANY(@ids) ORDER BY adjustment_id, line_no",
            new { ids },
            cancellationToken)).ToList();
        var variants = await catalog.GetVariantsAsync([.. lines.Select(line => line.VariantId).Distinct()], cancellationToken);

        return
        [
            .. rows.Select(row => new StockAdjustmentDto(
                row.Id,
                row.BranchId,
                row.Number,
                StockAdjustment.Format(row.Number),
                row.Status,
                row.ReasonCode,
                row.Note,
                row.ReversesId,
                row.PostedBy,
                Utc(row.PostedAt),
                row.TotalValue,
                Utc(row.CreatedAt),
                row.CreatedBy,
                row.Version,
                [.. lines.Where(line => line.AdjustmentId == row.Id).Select(line => new AdjustmentLineDto(
                    line.Id,
                    line.LineNo,
                    line.VariantId,
                    variants.GetValueOrDefault(line.VariantId)?.Sku ?? string.Empty,
                    variants.GetValueOrDefault(line.VariantId)?.DisplayName ?? string.Empty,
                    line.QuantityDelta,
                    line.UnitCost))])),
        ];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AdjustmentReasonDto>> ListReasonsAsync(CancellationToken cancellationToken) =>
        [.. (await session.QueryAsync<ReasonRow>("SELECT code, name, direction, requires_note, status FROM inventory.adjustment_reasons ORDER BY sort_order, code", null, cancellationToken))
            .Select(row => new AdjustmentReasonDto(row.Code, row.Name, row.Direction, row.RequiresNote, row.Status == "ACTIVE"))];

    // ---- alerts and discrepancies ----

    /// <inheritdoc />
    public async Task<CursorPage<StockAlertDto>> ListAlertsAsync(Guid? branchId, string? status, int limit, string? cursor, CancellationToken cancellationToken)
    {
        var has = CursorCodec.TryDecode<MovementPosition>(cursor, out var position);
        var rows = (await session.QueryAsync<AlertRow>(
            AlertSql("WHERE (@branchId::uuid IS NULL OR branch_id = @branchId) AND (@status::text IS NULL OR status = @status) AND (NOT @has OR triggered_at < @at OR (triggered_at = @at AND id < @id)) ORDER BY triggered_at DESC, id DESC LIMIT @take"),
            new { branchId, status, has, at = has ? position!.At : DateTime.UnixEpoch, id = has ? position!.Id : Guid.Empty, take = limit + 1 },
            cancellationToken)).ToList();
        var page = rows.Take(limit).ToList();
        var variants = await catalog.GetVariantsAsync([.. page.Select(row => row.VariantId).Distinct()], cancellationToken);
        var next = rows.Count > limit ? CursorCodec.Encode(new MovementPosition(page[^1].TriggeredAt, page[^1].Id)) : null;
        return new CursorPage<StockAlertDto>([.. page.Select(row => MapAlert(row, variants.GetValueOrDefault(row.VariantId)))], next);
    }

    /// <inheritdoc />
    public async Task<StockAlertDto?> GetAlertAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await session.QuerySingleOrDefaultAsync<AlertRow>(AlertSql("WHERE id = @id"), new { id }, cancellationToken);
        return row is null ? null : MapAlert(row, await catalog.GetVariantAsync(row.VariantId, cancellationToken));
    }

    private static string AlertSql(string tail) =>
        $"SELECT id, branch_id, variant_id, threshold, on_hand_at_trigger, status, triggered_at, cleared_at FROM inventory.stock_alerts {tail}";

    private static StockAlertDto MapAlert(AlertRow row, SellableVariant? variant) =>
        new(row.Id, row.BranchId, row.VariantId, variant?.Sku ?? string.Empty, variant?.DisplayName ?? string.Empty, row.Threshold, row.OnHandAtTrigger, row.Status, Utc(row.TriggeredAt), Utc(row.ClearedAt));

    /// <inheritdoc />
    public async Task<CursorPage<StockDiscrepancyDto>> ListDiscrepanciesAsync(Guid? branchId, string? status, int limit, string? cursor, CancellationToken cancellationToken)
    {
        var has = CursorCodec.TryDecode<MovementPosition>(cursor, out var position);
        var rows = (await session.QueryAsync<DiscrepancyRow>(
            DiscrepancySql("WHERE (@branchId::uuid IS NULL OR branch_id = @branchId) AND (@status::text IS NULL OR status = @status) AND (NOT @has OR created_at < @at OR (created_at = @at AND id < @id)) ORDER BY created_at DESC, id DESC LIMIT @take"),
            new { branchId, status, has, at = has ? position!.At : DateTime.UnixEpoch, id = has ? position!.Id : Guid.Empty, take = limit + 1 },
            cancellationToken)).ToList();
        var page = rows.Take(limit).ToList();
        var variants = await catalog.GetVariantsAsync([.. page.Select(row => row.VariantId).Distinct()], cancellationToken);
        var next = rows.Count > limit ? CursorCodec.Encode(new MovementPosition(page[^1].CreatedAt, page[^1].Id)) : null;
        return new CursorPage<StockDiscrepancyDto>([.. page.Select(row => MapDiscrepancy(row, variants.GetValueOrDefault(row.VariantId)))], next);
    }

    /// <inheritdoc />
    public async Task<StockDiscrepancyDto?> GetDiscrepancyAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await session.QuerySingleOrDefaultAsync<DiscrepancyRow>(DiscrepancySql("WHERE id = @id"), new { id }, cancellationToken);
        return row is null ? null : MapDiscrepancy(row, await catalog.GetVariantAsync(row.VariantId, cancellationToken));
    }

    private static string DiscrepancySql(string tail) =>
        $"SELECT id, branch_id, variant_id, sale_id, quantity_short, status, created_at, resolved_by, resolved_at, resolution_note FROM inventory.stock_discrepancies {tail}";

    private static StockDiscrepancyDto MapDiscrepancy(DiscrepancyRow row, SellableVariant? variant) =>
        new(row.Id, row.BranchId, row.VariantId, variant?.Sku ?? string.Empty, variant?.DisplayName ?? string.Empty, row.SaleId, row.QuantityShort, row.Status, Utc(row.CreatedAt), row.ResolvedBy, Utc(row.ResolvedAt), row.ResolutionNote);

    // ---- reorder suggestions ----

    /// <inheritdoc />
    public async Task<IReadOnlyList<ReorderSuggestionDto>> ReorderSuggestionsAsync(Guid branchId, CancellationToken cancellationToken)
    {
        var low = new List<StockLevelDto>();
        string? cursor = null;
        do
        {
            var page = await ListStockAsync(new StockListFilter(branchId, LowOnly: true, null, PageLimits.Max, cursor), cancellationToken);
            low.AddRange(page.Data);
            cursor = page.NextCursor;
        }
        while (cursor is not null && low.Count < LowScanCap);

        if (low.Count == 0)
        {
            return [];
        }

        var since = clock.UtcNow.AddDays(-30);
        var net = (await session.QueryAsync<SalesRow>(
            """
            SELECT variant_id, -sum(quantity) AS net_units
            FROM inventory.stock_movements
            WHERE branch_id = @branchId AND type IN ('SALE', 'SALE_VOID') AND created_at >= @since AND variant_id = ANY(@ids)
            GROUP BY variant_id
            """,
            new { branchId, since, ids = low.Select(level => level.VariantId).ToArray() },
            cancellationToken)).ToDictionary(row => row.VariantId, row => row.NetUnits);

        return
        [
            .. low.Select(level =>
                {
                    var netUnits = Math.Max(net.GetValueOrDefault(level.VariantId), 0m);
                    var avgDaily = decimal.Round(netUnits / 30m, 3);
                    decimal? cover = netUnits > 0 ? decimal.Round(Math.Max(level.OnHand, 0m) / (netUnits / 30m), 3) : null;

                    // Enough to cover another 30 days at the pace of the last 30.
                    var suggested = decimal.Round(Math.Max(netUnits - level.OnHand, 0m), 3);
                    return new ReorderSuggestionDto(level.VariantId, level.Sku, level.DisplayName, level.OnHand, level.Threshold ?? 0m, avgDaily, cover, suggested);
                })
                .OrderBy(suggestion => suggestion.DaysOfCover ?? decimal.MaxValue)
                .ThenBy(suggestion => suggestion.Sku, StringComparer.Ordinal),
        ];
    }

    // ---- rows and cursor positions ----

    private sealed record VariantPosition(Guid VariantId);

    private sealed record MovementPosition(DateTime At, Guid Id);

    private sealed record NumberPosition(long Number);

    private sealed class LevelRow
    {
        public Guid BranchId { get; set; }

        public Guid VariantId { get; set; }

        public decimal OnHand { get; set; }

        public decimal Reserved { get; set; }

        public decimal AvgCost { get; set; }

        public decimal? LowStockThreshold { get; set; }

        public DateTime UpdatedAt { get; set; }

        public int Version { get; set; }
    }

    private sealed class MovementRow
    {
        public Guid Id { get; set; }

        public Guid BranchId { get; set; }

        public Guid VariantId { get; set; }

        public string Type { get; set; } = string.Empty;

        public decimal Quantity { get; set; }

        public decimal UnitCost { get; set; }

        public decimal BalanceAfter { get; set; }

        public string? SourceType { get; set; }

        public Guid? SourceId { get; set; }

        public string? ReasonCode { get; set; }

        public string? Note { get; set; }

        public Guid? CreatedBy { get; set; }

        public DateTime CreatedAt { get; set; }

        public bool OfflineOrigin { get; set; }
    }

    private sealed class AdjustmentRow
    {
        public Guid Id { get; set; }

        public Guid BranchId { get; set; }

        public long Number { get; set; }

        public string Status { get; set; } = string.Empty;

        public string ReasonCode { get; set; } = string.Empty;

        public string? Note { get; set; }

        public Guid? ReversesId { get; set; }

        public Guid? PostedBy { get; set; }

        public DateTime? PostedAt { get; set; }

        public decimal? TotalValue { get; set; }

        public DateTime CreatedAt { get; set; }

        public Guid? CreatedBy { get; set; }

        public int Version { get; set; }
    }

    private sealed class AdjustmentLineRow
    {
        public Guid Id { get; set; }

        public Guid AdjustmentId { get; set; }

        public int LineNo { get; set; }

        public Guid VariantId { get; set; }

        public decimal QuantityDelta { get; set; }

        public decimal? UnitCost { get; set; }
    }

    private sealed class ReasonRow
    {
        public string Code { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string Direction { get; set; } = string.Empty;

        public bool RequiresNote { get; set; }

        public string Status { get; set; } = string.Empty;
    }

    private sealed class AlertRow
    {
        public Guid Id { get; set; }

        public Guid BranchId { get; set; }

        public Guid VariantId { get; set; }

        public decimal Threshold { get; set; }

        public decimal OnHandAtTrigger { get; set; }

        public string Status { get; set; } = string.Empty;

        public DateTime TriggeredAt { get; set; }

        public DateTime? ClearedAt { get; set; }
    }

    private sealed class DiscrepancyRow
    {
        public Guid Id { get; set; }

        public Guid BranchId { get; set; }

        public Guid VariantId { get; set; }

        public Guid? SaleId { get; set; }

        public decimal QuantityShort { get; set; }

        public string Status { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; }

        public Guid? ResolvedBy { get; set; }

        public DateTime? ResolvedAt { get; set; }

        public string? ResolutionNote { get; set; }
    }

    private sealed class SalesRow
    {
        public Guid VariantId { get; set; }

        public decimal NetUnits { get; set; }
    }
}
