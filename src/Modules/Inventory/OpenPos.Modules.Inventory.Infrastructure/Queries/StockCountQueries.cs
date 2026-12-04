// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Queries;

/// <summary>Dapper reads of the physical counts. Variant data (SKU, name) comes from <see cref="ICatalogReader"/>.</summary>
/// <param name="session">The shared database session (Dapper).</param>
/// <param name="catalog">Reads variant data from the Catalog module.</param>
internal sealed class StockCountQueries(IDbSession session, ICatalogReader catalog) : IStockCountQueries
{
    /// <summary>The sorts of <c>GET /stock-counts</c>: by number (default, newest first) or creation time.</summary>
    public static readonly SortDefinition<CountRow> CountSort = new(
        [new("created_at", "created_at", SortType.Timestamp, row => row.CreatedAt)],
        new("number", "number", SortType.Integer, row => row.Number),
        "-number");

    /// <summary>The sorts of the lines of <c>GET /stock-counts/{id}</c>: by position (default) or variant id.</summary>
    public static readonly SortDefinition<CountLineRow> LineSort = new(
        [new("variant_id", "variant_id", SortType.Guid, row => row.VariantId)],
        new("line_no", "line_no", SortType.Integer, row => row.LineNo),
        "line_no");

    private const string CountSql =
        """
        SELECT c.id, c.branch_id, c.number, c.scope, c.status, c.note, c.uncounted_policy, c.created_by, c.created_at, c.submitted_by, c.submitted_at,
               c.posted_by, c.posted_at, c.approved_by, c.cancelled_at, c.version,
               (SELECT count(*) FROM inventory.stock_count_lines l WHERE l.count_id = c.id)::int AS lines_total,
               (SELECT count(*) FROM inventory.stock_count_lines l WHERE l.count_id = c.id AND l.counted_quantity IS NOT NULL)::int AS lines_counted,
               (SELECT count(*) FROM inventory.stock_count_lines l
                 WHERE l.count_id = c.id AND l.counted_quantity IS NOT NULL AND coalesce(l.difference, l.counted_quantity - l.expected_quantity) <> 0)::int AS lines_with_difference
        FROM inventory.stock_counts c
        """;

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static DateTimeOffset? Utc(DateTime? value) => value is { } moment ? Utc(moment) : null;

    /// <inheritdoc />
    public async Task<Result<StockCountDto>> GetAsync(Guid id, CountLinesFilter filter, CancellationToken cancellationToken)
    {
        Result<SortPlan<CountLineRow>> planned = LineSort.Prepare(filter.Sort, filter.Cursor);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var row = await session.QuerySingleOrDefaultAsync<CountRow>($"{CountSql} WHERE c.id = @id", new { id }, cancellationToken);
        if (row is null)
        {
            return StockCountErrors.NotFound();
        }

        // Blind count (INV-04 RN-7): while OPEN, only whoever can approve counts sees what the system expected.
        var blind = row.Status == "OPEN" && !filter.CanSeeExpected;
        if (blind && filter.OnlyDifferences)
        {
            return StockCountErrors.BlindCount();
        }

        var plan = planned.Value;
        var parameters = new DynamicParameters(new { id, take = filter.Limit + 1 });
        parameters.AddDynamicParams(plan.Keyset.Parameters);
        var lines = (await session.QueryAsync<CountLineRow>(
            $"""
            SELECT id, line_no, variant_id, expected_quantity, counted_quantity, counted_at, counted_by, difference, unit_cost_at_post, movement_id
            FROM inventory.stock_count_lines
            WHERE count_id = @id AND {plan.Keyset.Sql}
              {(filter.OnlyDifferences ? "AND counted_quantity IS NOT NULL AND coalesce(difference, counted_quantity - expected_quantity) <> 0" : string.Empty)}
            ORDER BY {plan.OrderBy}
            LIMIT @take
            """,
            parameters,
            cancellationToken)).ToList();

        var page = lines.Take(filter.Limit).ToList();
        var variants = await catalog.GetVariantsAsync([.. page.Select(line => line.VariantId)], cancellationToken);
        var next = lines.Count > filter.Limit ? plan.EncodeCursor(page[^1]) : null;
        var dtos = page.Select(line => MapLine(line, variants.GetValueOrDefault(line.VariantId), blind)).ToList();
        return Map(row, blind, new CursorPage<StockCountLineDto>(dtos, next));
    }

    /// <inheritdoc />
    public async Task<Result<CursorPage<StockCountDto>>> ListAsync(Guid branchId, string? status, bool canSeeExpected, int limit, string? cursor, string? sort, CancellationToken cancellationToken)
    {
        Result<SortPlan<CountRow>> planned = CountSort.Prepare(sort, cursor);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var plan = planned.Value;
        var parameters = new DynamicParameters(new { branchId, status, take = limit + 1 });
        parameters.AddDynamicParams(plan.Keyset.Parameters);
        var rows = (await session.QueryAsync<CountRow>(
            $"{CountSql} WHERE c.branch_id = @branchId AND (@status::text IS NULL OR c.status = @status) AND {plan.Keyset.Sql} ORDER BY {plan.OrderBy} LIMIT @take",
            parameters,
            cancellationToken)).ToList();
        var page = rows.Take(limit).ToList();
        var next = rows.Count > limit ? plan.EncodeCursor(page[^1]) : null;
        return new CursorPage<StockCountDto>([.. page.Select(row => Map(row, row.Status == "OPEN" && !canSeeExpected, null))], next);
    }

    private static StockCountDto Map(CountRow row, bool blind, CursorPage<StockCountLineDto>? lines) =>
        new(
            row.Id,
            row.BranchId,
            row.Number,
            StockCount.Format(row.Number),
            row.Scope,
            row.Status,
            row.Note,
            row.UncountedPolicy,
            row.CreatedBy,
            Utc(row.CreatedAt),
            row.SubmittedBy,
            Utc(row.SubmittedAt),
            row.PostedBy,
            Utc(row.PostedAt),
            row.ApprovedBy,
            Utc(row.CancelledAt),
            row.LinesTotal,
            row.LinesCounted,
            blind ? null : row.LinesWithDifference,
            row.Version,
            lines);

    private static StockCountLineDto MapLine(CountLineRow row, SellableVariant? variant, bool blind) =>
        new(
            row.Id,
            row.LineNo,
            row.VariantId,
            variant?.Sku ?? string.Empty,
            variant?.DisplayName ?? string.Empty,
            blind ? null : row.ExpectedQuantity,
            row.CountedQuantity,
            Utc(row.CountedAt),
            row.CountedBy,
            blind ? null : row.Difference ?? (row.CountedQuantity - row.ExpectedQuantity),
            row.UnitCostAtPost,
            row.MovementId);

    internal sealed class CountRow
    {
        public Guid Id { get; set; }

        public Guid BranchId { get; set; }

        public long Number { get; set; }

        public string Scope { get; set; } = string.Empty;

        public string Status { get; set; } = string.Empty;

        public string? Note { get; set; }

        public string? UncountedPolicy { get; set; }

        public Guid? CreatedBy { get; set; }

        public DateTime CreatedAt { get; set; }

        public Guid? SubmittedBy { get; set; }

        public DateTime? SubmittedAt { get; set; }

        public Guid? PostedBy { get; set; }

        public DateTime? PostedAt { get; set; }

        public Guid? ApprovedBy { get; set; }

        public DateTime? CancelledAt { get; set; }

        public int Version { get; set; }

        public int LinesTotal { get; set; }

        public int LinesCounted { get; set; }

        public int LinesWithDifference { get; set; }
    }

    internal sealed class CountLineRow
    {
        public Guid Id { get; set; }

        public int LineNo { get; set; }

        public Guid VariantId { get; set; }

        public decimal? ExpectedQuantity { get; set; }

        public decimal? CountedQuantity { get; set; }

        public DateTime? CountedAt { get; set; }

        public Guid? CountedBy { get; set; }

        public decimal? Difference { get; set; }

        public decimal? UnitCostAtPost { get; set; }

        public Guid? MovementId { get; set; }
    }
}
