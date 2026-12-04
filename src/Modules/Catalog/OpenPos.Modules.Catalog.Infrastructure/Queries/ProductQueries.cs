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

    public ProductDto ToDto(ProductExtras extras)
    {
        var variants = extras.VariantsOf(Id);
        return new(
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
            variants.First(variant => variant.Id == VariantId),
            extras.OptionsOf(Id),
            variants,
            extras.ModifierGroupsOf(Id),
            CatalogSql.Utc(UpdatedAt),
            Version);
    }
}

/// <summary>A variant as a row of the variants query (no product columns).</summary>
internal sealed class VariantRow
{
    public Guid VariantId { get; set; }

    public Guid ProductId { get; set; }

    public string Sku { get; set; } = string.Empty;

    public string? NameSuffix { get; set; }

    public decimal Price { get; set; }

    public decimal Cost { get; set; }

    public bool IsDefault { get; set; }

    public decimal? LowStockThreshold { get; set; }

    public string VariantStatus { get; set; } = string.Empty;

    public int VariantVersion { get; set; }
}

/// <summary>The variants, barcodes, option axes and option values of a set of products, read in a few round trips.</summary>
internal sealed class ProductExtras
{
    private readonly Dictionary<Guid, IReadOnlyList<VariantDto>> _variants;
    private readonly Dictionary<Guid, IReadOnlyList<ProductOptionDto>> _options;
    private readonly Dictionary<Guid, IReadOnlyList<ModifierGroupDto>> _modifiers;

    private ProductExtras(Dictionary<Guid, IReadOnlyList<VariantDto>> variants, Dictionary<Guid, IReadOnlyList<ProductOptionDto>> options, Dictionary<Guid, IReadOnlyList<ModifierGroupDto>> modifiers)
    {
        _variants = variants;
        _options = options;
        _modifiers = modifiers;
    }

    public IReadOnlyList<ModifierGroupDto> ModifierGroupsOf(Guid productId) => _modifiers.TryGetValue(productId, out var list) ? list : [];

    public IReadOnlyList<VariantDto> VariantsOf(Guid productId) => _variants.TryGetValue(productId, out var list) ? list : [];

    public IReadOnlyList<ProductOptionDto> OptionsOf(Guid productId) => _options.TryGetValue(productId, out var list) ? list : [];

    public static async Task<ProductExtras> LoadAsync(IDbSession session, IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken)
    {
        if (productIds.Count == 0)
        {
            return new ProductExtras([], [], []);
        }

        var ids = productIds.ToArray();
        var rows = (await session.QueryAsync<VariantRow>(
            """
            SELECT v.id AS variant_id, v.product_id, v.sku, v.name_suffix, v.price, v.cost, v.is_default, v.low_stock_threshold, v.status AS variant_status, v.version AS variant_version
              FROM catalog.product_variants v
             WHERE v.product_id = ANY(@ids) AND v.deleted_at IS NULL
             ORDER BY v.is_default DESC, v.created_at, v.id
            """,
            new { ids },
            cancellationToken)).ToList();
        var variantIds = rows.Select(row => row.VariantId).ToArray();
        var barcodes = (await session.QueryAsync<(Guid VariantId, string Code, string Symbology)>(
            "SELECT variant_id AS VariantId, code AS Code, symbology AS Symbology FROM catalog.variant_barcodes WHERE variant_id = ANY(@ids) ORDER BY created_at, code",
            new { ids = variantIds },
            cancellationToken)).ToLookup(row => row.VariantId, row => new BarcodeDto(row.Code, row.Symbology));
        var optionValues = await OptionValueReader.LoadAsync(session, variantIds, cancellationToken);

        var variants = rows
            .GroupBy(row => row.ProductId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<VariantDto>)[.. group.Select(row => new VariantDto(
                    row.VariantId,
                    row.Sku,
                    row.NameSuffix,
                    row.Price,
                    row.Cost,
                    row.IsDefault,
                    row.LowStockThreshold,
                    CatalogSql.ParseStatus(row.VariantStatus),
                    [.. barcodes[row.VariantId]],
                    optionValues.TryGetValue(row.VariantId, out var values) ? values : [],
                    row.VariantVersion))]);

        var optionRows = await session.QueryAsync<(Guid Id, Guid ProductId, string Name, int Position, Guid ValueId, string Value, int SortOrder)>(
            """
            SELECT o.id AS Id, o.product_id AS ProductId, o.name AS Name, o.position AS Position, ov.id AS ValueId, ov.value AS Value, ov.sort_order AS SortOrder
              FROM catalog.product_options o JOIN catalog.product_option_values ov ON ov.option_id = o.id
             WHERE o.product_id = ANY(@ids)
             ORDER BY o.position, ov.sort_order
            """,
            new { ids },
            cancellationToken);
        var options = optionRows
            .GroupBy(row => row.ProductId)
            .ToDictionary(
                product => product.Key,
                product => (IReadOnlyList<ProductOptionDto>)[.. product
                    .GroupBy(row => (row.Id, row.Name, row.Position))
                    .OrderBy(option => option.Key.Position)
                    .Select(option => new ProductOptionDto(option.Key.Id, option.Key.Name, option.Key.Position, [.. option.Select(row => new ProductOptionValueDto(row.ValueId, row.Value, row.SortOrder))]))]);
        return new ProductExtras(variants, options, await ModifierGroupReader.LoadAsync(session, ids, cancellationToken));
    }
}

/// <summary>Reads the option values of variants (shared by the product reads and the POS).</summary>
internal static class OptionValueReader
{
    public static async Task<Dictionary<Guid, IReadOnlyList<VariantOptionValueDto>>> LoadAsync(IDbSession session, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken)
    {
        if (variantIds.Count == 0)
        {
            return [];
        }

        var rows = await session.QueryAsync<(Guid VariantId, Guid OptionId, string Option, Guid ValueId, string Value)>(
            """
            SELECT vov.variant_id AS VariantId, o.id AS OptionId, o.name AS Option, ov.id AS ValueId, ov.value AS Value
              FROM catalog.variant_option_values vov
              JOIN catalog.product_options o ON o.id = vov.option_id
              JOIN catalog.product_option_values ov ON ov.id = vov.value_id
             WHERE vov.variant_id = ANY(@ids)
             ORDER BY o.position
            """,
            new { ids = variantIds.ToArray() },
            cancellationToken);
        return rows.GroupBy(row => row.VariantId).ToDictionary(
            group => group.Key,
            group => (IReadOnlyList<VariantOptionValueDto>)[.. group.Select(row => new VariantOptionValueDto(row.OptionId, row.Option, row.ValueId, row.Value))]);
    }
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
        return row is null ? null : row.ToDto(await ProductExtras.LoadAsync(session, [row.Id], cancellationToken));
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
        var extras = await ProductExtras.LoadAsync(session, page.Select(row => row.Id).ToList(), cancellationToken);
        var data = page.Select(row => row.ToDto(extras)).ToList();
        var next = rows.Count > filter.Limit ? plan.EncodeCursor(page[^1]) : null;
        return new CursorPage<ProductDto>(data, next);
    }

    public async Task<VariantDto?> GetVariantAsync(Guid variantId, CancellationToken cancellationToken)
    {
        var row = await session.QuerySingleOrDefaultAsync<ProductRow>(
            $"SELECT {CatalogSql.ProductColumns} FROM catalog.product_variants v JOIN catalog.products p ON p.id = v.product_id WHERE v.id = @variantId AND v.deleted_at IS NULL AND p.deleted_at IS NULL",
            new { variantId },
            cancellationToken);
        return row is null ? null : row.ToDto(await ProductExtras.LoadAsync(session, [row.Id], cancellationToken)).Variants.FirstOrDefault(variant => variant.Id == variantId);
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
