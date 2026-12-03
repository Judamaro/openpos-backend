// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Queries;

/// <summary>Shared SQL pieces and row mapping of the catalog read side.</summary>
internal static partial class CatalogSql
{
    public const string ProductColumns =
        """
        p.id, p.category_id, p.name, p.description, p.brand, p.tax_profile_id, p.track_stock, p.sell_by, p.uom, p.allow_zero_price,
        p.allow_negative_stock, p.no_discount, p.image_asset_id, p.status, p.created_at, p.updated_at, p.version,
        v.id AS variant_id, v.sku, v.name_suffix, v.price, v.cost, v.is_default, v.low_stock_threshold, v.status AS variant_status, v.version AS variant_version
        """;

    public const string ProductFrom =
        """
        FROM catalog.products p
        JOIN catalog.product_variants v ON v.product_id = p.id AND v.is_default AND v.deleted_at IS NULL
        """;

    /// <summary>Descendants of a category, the category included.</summary>
    public const string CategorySubtree =
        """
        (WITH RECURSIVE sub AS (
            SELECT id FROM catalog.categories WHERE id = @category
            UNION ALL
            SELECT c.id FROM catalog.categories c JOIN sub ON c.parent_id = sub.id)
         SELECT id FROM sub)
        """;

    /// <summary>Effective tax profile id of the product aliased <c>p</c>: own, nearest category with one, or the business default.</summary>
    public const string EffectiveTaxProfile =
        """
        COALESCE(p.tax_profile_id,
            (WITH RECURSIVE chain(id, parent_id, tax_profile_id, depth) AS (
                SELECT c.id, c.parent_id, c.tax_profile_id, 1 FROM catalog.categories c WHERE c.id = p.category_id
                UNION ALL
                SELECT c.id, c.parent_id, c.tax_profile_id, chain.depth + 1 FROM catalog.categories c JOIN chain ON c.id = chain.parent_id WHERE chain.depth < 8)
             SELECT tax_profile_id FROM chain WHERE tax_profile_id IS NOT NULL ORDER BY depth LIMIT 1),
            (SELECT id FROM catalog.tax_profiles WHERE is_default LIMIT 1))
        """;

    public static string EscapeLike(string value) => value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

    /// <summary><c>cafe mol</c> becomes <c>cafe:* &amp; mol:*</c>; null when the text has no letters or digits.</summary>
    public static string? PrefixTsQuery(string text)
    {
        var words = Word().Matches(text.ToLowerInvariant()).Select(item => item.Value).Take(8).ToList();
        return words.Count == 0 ? null : string.Join(" & ", words.Select(word => word + ":*"));
    }

    public static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    public static SellBy ParseSellBy(string value) => value == "WEIGHT" ? SellBy.Weight : SellBy.Unit;

    public static ItemStatus ParseStatus(string value) => value == "ARCHIVED" ? ItemStatus.Archived : ItemStatus.Active;

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();
}

internal sealed class ProductRow
{
    public Guid Id { get; set; }

    public Guid? CategoryId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string? Brand { get; set; }

    public Guid? TaxProfileId { get; set; }

    public bool TrackStock { get; set; }

    public string SellBy { get; set; } = string.Empty;

    public string Uom { get; set; } = string.Empty;

    public bool AllowZeroPrice { get; set; }

    public bool AllowNegativeStock { get; set; }

    public bool NoDiscount { get; set; }

    public Guid? ImageAssetId { get; set; }

    public string Status { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public int Version { get; set; }

    public Guid VariantId { get; set; }

    public string Sku { get; set; } = string.Empty;

    public string? NameSuffix { get; set; }

    public decimal Price { get; set; }

    public decimal Cost { get; set; }

    public bool IsDefault { get; set; }

    public decimal? LowStockThreshold { get; set; }

    public string VariantStatus { get; set; } = string.Empty;

    public int VariantVersion { get; set; }

    public ProductDto ToDto(IReadOnlyList<BarcodeDto> barcodes) => new(
        Id,
        CategoryId,
        Name,
        Description,
        Brand,
        TaxProfileId,
        TrackStock,
        CatalogSql.ParseSellBy(SellBy),
        Uom,
        AllowZeroPrice,
        AllowNegativeStock,
        NoDiscount,
        ImageAssetId,
        CatalogSql.ParseStatus(Status),
        new VariantDto(VariantId, Sku, NameSuffix, Price, Cost, IsDefault, LowStockThreshold, CatalogSql.ParseStatus(VariantStatus), barcodes, VariantVersion),
        CatalogSql.Utc(UpdatedAt),
        Version);
}

internal sealed class ProductQueries(IDbSession session) : IProductQueries
{
    /// <summary>The sorts of <c>GET /products</c>; the default is the name (case-insensitive), as before.</summary>
    public static readonly SortDefinition<ProductRow> Sort = new(
        [
            new("name", "lower(p.name)", SortType.Text, row => row.Name.ToLowerInvariant()),
            new("sku", "v.sku", SortType.Text, row => row.Sku),
            new("price", "v.price", SortType.Decimal, row => row.Price),
            new("created_at", "p.created_at", SortType.Timestamp, row => row.CreatedAt),
            new("updated_at", "p.updated_at", SortType.Timestamp, row => row.UpdatedAt),
        ],
        new("id", "p.id", SortType.Guid, row => row.Id),
        "name");

    public async Task<ProductDto?> GetAsync(Guid productId, CancellationToken cancellationToken)
    {
        var row = await session.QuerySingleOrDefaultAsync<ProductRow>(
            $"SELECT {CatalogSql.ProductColumns} {CatalogSql.ProductFrom} WHERE p.id = @productId AND p.deleted_at IS NULL",
            new { productId },
            cancellationToken);
        return row is null ? null : row.ToDto(await BarcodesAsync([row.VariantId], cancellationToken) is var map && map.TryGetValue(row.VariantId, out var list) ? list : []);
    }

    public async Task<Result<CursorPage<ProductDto>>> ListAsync(ProductListFilter filter, CancellationToken cancellationToken)
    {
        Result<SortPlan<ProductRow>> planned = Sort.Prepare(filter.Sort, filter.Cursor);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var plan = planned.Value;
        var parameters = new DynamicParameters();
        var where = new List<string> { "p.deleted_at IS NULL" };
        if (!string.IsNullOrWhiteSpace(filter.Query))
        {
            where.Add("catalog.immutable_unaccent(lower(p.name || ' ' || coalesce(p.brand, '') || ' ' || v.sku)) LIKE '%' || catalog.immutable_unaccent(lower(@q)) || '%' ESCAPE '\\'");
            parameters.Add("q", CatalogSql.EscapeLike(filter.Query.Trim()));
        }

        if (filter.Status is { } status)
        {
            where.Add("p.status = @status");
            parameters.Add("status", status == ItemStatus.Archived ? "ARCHIVED" : "ACTIVE");
        }

        if (filter.CategoryId is { } category)
        {
            where.Add($"p.category_id IN {CatalogSql.CategorySubtree}");
            parameters.Add("category", category);
        }

        where.Add(plan.Keyset.Sql);
        parameters.AddDynamicParams(plan.Keyset.Parameters);

        parameters.Add("limit", filter.Limit + 1);
        var rows = (await session.QueryAsync<ProductRow>(
            $"SELECT {CatalogSql.ProductColumns} {CatalogSql.ProductFrom} WHERE {string.Join(" AND ", where)} ORDER BY {plan.OrderBy} LIMIT @limit",
            parameters,
            cancellationToken)).ToList();

        var page = rows.Take(filter.Limit).ToList();
        var barcodes = await BarcodesAsync(page.Select(row => row.VariantId).ToList(), cancellationToken);
        var data = page.Select(row => row.ToDto(barcodes.TryGetValue(row.VariantId, out var list) ? list : [])).ToList();
        var next = rows.Count > filter.Limit ? plan.EncodeCursor(page[^1]) : null;
        return new CursorPage<ProductDto>(data, next);
    }

    public async Task<VariantDto?> GetVariantAsync(Guid variantId, CancellationToken cancellationToken)
    {
        var row = await session.QuerySingleOrDefaultAsync<ProductRow>(
            $"SELECT {CatalogSql.ProductColumns} FROM catalog.product_variants v JOIN catalog.products p ON p.id = v.product_id WHERE v.id = @variantId AND v.deleted_at IS NULL AND p.deleted_at IS NULL",
            new { variantId },
            cancellationToken);
        return row?.ToDto(await BarcodesAsync([row.VariantId], cancellationToken) is var map && map.TryGetValue(row.VariantId, out var list) ? list : []).Variant;
    }

    public async Task<Result<CursorPage<PriceHistoryDto>>> PriceHistoryAsync(Guid variantId, int limit, string? cursor, CancellationToken cancellationToken)
    {
        Result<SortPlan<HistoryRow>> planned = HistorySort.Prepare(null, cursor);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var plan = planned.Value;
        var parameters = new DynamicParameters(new { variantId, limit = limit + 1 });
        parameters.AddDynamicParams(plan.Keyset.Parameters);
        var rows = (await session.QueryAsync<HistoryRow>(
            $"""
            SELECT id, variant_id, old_price, new_price, old_cost, new_cost, changed_by, changed_at, reason
              FROM catalog.price_history WHERE variant_id = @variantId AND {plan.Keyset.Sql}
             ORDER BY {plan.OrderBy} LIMIT @limit
            """,
            parameters,
            cancellationToken)).ToList();
        var page = rows.Take(limit).ToList();
        var data = page.Select(row => new PriceHistoryDto(row.Id, row.VariantId, row.OldPrice, row.NewPrice, row.OldCost, row.NewCost, row.ChangedBy, CatalogSql.Utc(row.ChangedAt), row.Reason)).ToList();
        return new CursorPage<PriceHistoryDto>(data, rows.Count > limit ? plan.EncodeCursor(page[^1]) : null);
    }

    private async Task<Dictionary<Guid, IReadOnlyList<BarcodeDto>>> BarcodesAsync(IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken)
    {
        var rows = await session.QueryAsync<(Guid VariantId, string Code, string Symbology)>(
            "SELECT variant_id AS VariantId, code AS Code, symbology AS Symbology FROM catalog.variant_barcodes WHERE variant_id = ANY(@ids) ORDER BY created_at, code",
            new { ids = variantIds.ToArray() },
            cancellationToken);
        return rows.GroupBy(row => row.VariantId).ToDictionary(group => group.Key, group => (IReadOnlyList<BarcodeDto>)[.. group.Select(row => new BarcodeDto(row.Code, row.Symbology))]);
    }

    private static readonly SortDefinition<HistoryRow> HistorySort = new(
        [new("changed_at", "changed_at", SortType.Timestamp, row => row.ChangedAt)],
        new("id", "id", SortType.Guid, row => row.Id),
        "-changed_at");

    private sealed class HistoryRow
    {
        public Guid Id { get; set; }

        public Guid VariantId { get; set; }

        public decimal OldPrice { get; set; }

        public decimal NewPrice { get; set; }

        public decimal OldCost { get; set; }

        public decimal NewCost { get; set; }

        public Guid? ChangedBy { get; set; }

        public DateTime ChangedAt { get; set; }

        public string? Reason { get; set; }
    }
}
