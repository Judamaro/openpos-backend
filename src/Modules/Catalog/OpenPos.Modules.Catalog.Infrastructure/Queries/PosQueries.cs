// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Queries;

internal class PosVariantRow
{
    public Guid Id { get; set; }

    public Guid ProductId { get; set; }

    public string Sku { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public decimal Price { get; set; }

    public Guid? TaxProfileId { get; set; }

    public string SellBy { get; set; } = string.Empty;

    public string Uom { get; set; } = string.Empty;

    public bool TrackStock { get; set; }

    public bool AllowNegativeStock { get; set; }

    public bool NoDiscount { get; set; }

    public Guid? CategoryId { get; set; }

    public Guid? ImageAssetId { get; set; }

    public DateTime ChangedAt { get; set; }

    public bool Removed { get; set; }

    public PosVariantDto ToDto() => new(
        Id,
        ProductId,
        Sku,
        DisplayName,
        Price,
        TaxProfileId,
        CatalogSql.ParseSellBy(SellBy),
        Uom,
        TrackStock,
        AllowNegativeStock,
        NoDiscount,
        CategoryId,
        ImageAssetId,
        ImageAssetId is { } asset ? $"/api/v1/assets/{asset}" : null,
        null,
        [],
        []);
}

/// <summary>Dapper reads of the POS (CAT-04): search, single variant and the offline snapshot.</summary>
internal sealed class PosQueries(IDbSession session) : IPosQueries
{
    private static readonly string Columns =
        $"""
        v.id, p.id AS product_id, v.sku, p.name || coalesce(' ' || nullif(v.name_suffix, ''), '') AS display_name, v.price,
        {CatalogSql.EffectiveTaxProfile} AS tax_profile_id, p.sell_by, p.uom, p.track_stock, p.allow_negative_stock, p.no_discount,
        p.category_id, p.image_asset_id, GREATEST(v.updated_at, p.updated_at) AS changed_at
        """;

    private const string From =
        """
        FROM catalog.product_variants v
        JOIN catalog.products p ON p.id = v.product_id
        """;

    public async Task<PosVariantDto?> GetPosVariantAsync(Guid variantId, CancellationToken cancellationToken)
    {
        var row = await session.QuerySingleOrDefaultAsync<PosVariantRow>(
            $"SELECT {Columns} {From} WHERE v.id = @variantId AND v.deleted_at IS NULL AND p.deleted_at IS NULL AND v.status = 'ACTIVE' AND p.status = 'ACTIVE'",
            new { variantId },
            cancellationToken);
        return row is null ? null : (await WithOptionValues([row], cancellationToken))[0];
    }

    private async Task<IReadOnlyList<PosVariantDto>> WithOptionValues(IReadOnlyList<PosVariantRow> rows, CancellationToken cancellationToken)
    {
        var values = await OptionValueReader.LoadAsync(session, [.. rows.Select(row => row.Id)], cancellationToken);
        var modifiers = await ModifierGroupReader.LoadAsync(session, [.. rows.Select(row => row.ProductId).Distinct()], cancellationToken);
        return [.. rows.Select(row => row.ToDto() with
        {
            OptionValues = values.TryGetValue(row.Id, out var list) ? list : [],
            ModifierGroups = modifiers.TryGetValue(row.ProductId, out var groups) ? groups : [],
        })];
    }

    /// <summary>The pg_trgm index needs at least one trigram: shorter queries match every row of it, so the substring branch is skipped for them.</summary>
    private const int MinSubstringLength = 3;

    public async Task<IReadOnlyList<PosVariantDto>> SearchAsync(string query, int limit, Guid? categoryId, CancellationToken cancellationToken)
    {
        var tsquery = CatalogSql.PrefixTsQuery(query);
        var textMatch = tsquery is null
            ? string.Empty
            : "to_tsvector('simple', catalog.immutable_unaccent(lower(m.name || ' ' || coalesce(m.brand, '')))) @@ to_tsquery('simple', catalog.immutable_unaccent(@tsq))";
        var substring = query.Trim().Length < MinSubstringLength
            ? string.Empty
            : "catalog.immutable_unaccent(lower(m.name)) LIKE @contains ESCAPE '\\'";
        var nameMatch = string.Join(" OR ", new[] { textMatch, substring }.Where(part => part.Length > 0));
        if (nameMatch.Length == 0)
        {
            nameMatch = "FALSE";
        }

        var category = categoryId is null ? string.Empty : $"AND p.category_id IN {CatalogSql.CategorySubtree}";

        // The three predicates live in two tables (name and brand on products, sku on variants). Written as one OR in the
        // WHERE clause they cannot use any index and PostgreSQL evaluates unaccent over the whole joined catalog (F9f). Each
        // branch is therefore resolved on its own table with its own index into a small candidate set (a CTE the planner
        // may not inline), which is then joined, filtered for sellability and ranked exactly as before. A query of fewer than three characters only uses the SKU prefix and the word-prefix
        // branches (CAT-04 RN-3): pg_trgm has no trigram to look up, so the substring branch would read the whole index and unaccent every row.
        var rows = await session.QueryAsync<PosVariantRow>(
            $"""
            WITH candidates AS MATERIALIZED (
                SELECT sv.id
                  FROM catalog.product_variants sv
                 WHERE sv.deleted_at IS NULL AND lower(sv.sku) LIKE @skuPrefix ESCAPE '\'
                UNION
                SELECT cv.id
                  FROM catalog.products m
                  JOIN catalog.product_variants cv ON cv.product_id = m.id
                 WHERE m.deleted_at IS NULL
                   AND ({nameMatch})
            )
            SELECT {Columns}
              FROM candidates c
              JOIN catalog.product_variants v ON v.id = c.id
              JOIN catalog.products p ON p.id = v.product_id
              LEFT JOIN catalog.variant_sales_stats s ON s.variant_id = v.id
             WHERE v.deleted_at IS NULL AND p.deleted_at IS NULL AND v.status = 'ACTIVE' AND p.status = 'ACTIVE'
               {category}
             ORDER BY (lower(v.sku) = lower(@q) OR catalog.immutable_unaccent(lower(p.name)) = catalog.immutable_unaccent(lower(@q))) DESC,
                      coalesce(s.units_30d, 0) DESC, p.name, v.id
             LIMIT @limit
            """,
            new
            {
                q = query,
                tsq = tsquery,
                skuPrefix = CatalogSql.EscapeLike(query.ToLowerInvariant()) + "%",
                contains = "%" + CatalogSql.EscapeLike(query.ToLowerInvariant()) + "%",
                category = categoryId,
                limit,
            },
            cancellationToken);
        return await WithOptionValues([.. rows], cancellationToken);
    }

    public async Task<(IReadOnlyList<PosVariantDto> Changed, IReadOnlyList<Guid> Deleted, SnapshotPosition? Last, bool HasMore)> SnapshotAsync(
        SnapshotPosition? since,
        int limit,
        DateTimeOffset? changedUpTo,
        CancellationToken cancellationToken)
    {
        var upTo = changedUpTo?.UtcDateTime;
        var at = (since?.At ?? DateTimeOffset.UnixEpoch).UtcDateTime;
        var id = since?.Id ?? Guid.Empty;
        var rows = (await session.QueryAsync<PosVariantRow>(
            $"""
            SELECT {Columns}, (v.deleted_at IS NOT NULL OR p.deleted_at IS NOT NULL OR v.status <> 'ACTIVE' OR p.status <> 'ACTIVE') AS removed
              {From}
             WHERE (GREATEST(v.updated_at, p.updated_at), v.id) > (@at, @id)
               AND (@upTo::timestamptz IS NULL OR GREATEST(v.updated_at, p.updated_at) <= @upTo::timestamptz)
             ORDER BY GREATEST(v.updated_at, p.updated_at), v.id
             LIMIT @limit
            """,
            new { at, id, upTo, limit = limit + 1 },
            cancellationToken)).ToList();

        var page = rows.Take(limit).ToList();
        var last = page.Count == 0 ? null : new SnapshotPosition(CatalogSql.Utc(page[^1].ChangedAt), page[^1].Id);
        return (
            await WithOptionValues([.. page.Where(row => !row.Removed)], cancellationToken),
            [.. page.Where(row => row.Removed).Select(row => row.Id)],
            last,
            rows.Count > limit);
    }

    /// <inheritdoc />
    public async Task<SnapshotPosition?> LatestPositionAsync(CancellationToken cancellationToken)
    {
        var row = await session.QuerySingleOrDefaultAsync<PositionRow>(
            $"""
            SELECT v.id, GREATEST(v.updated_at, p.updated_at) AS changed_at
              {From}
             ORDER BY GREATEST(v.updated_at, p.updated_at) DESC, v.id DESC
             LIMIT 1
            """,
            null,
            cancellationToken);
        return row is null ? null : new SnapshotPosition(CatalogSql.Utc(row.ChangedAt), row.Id);
    }

    private sealed class PositionRow
    {
        public Guid Id { get; set; }

        public DateTime ChangedAt { get; set; }
    }
}
