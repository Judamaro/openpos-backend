// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Services;

/// <summary>Public read API of the catalog for other modules. Uses the caller's connection and transaction.</summary>
internal sealed class CatalogReader(IDbSession session, IOptions<ScaleBarcodeOptions> scaleOptions) : ICatalogReader
{
    private const string Columns =
        """
        v.id, p.id AS product_id, p.category_id, v.sku, p.name || coalesce(' ' || nullif(v.name_suffix, ''), '') AS display_name, v.price, v.cost,
        p.track_stock, p.sell_by, p.uom, p.allow_negative_stock, p.allow_zero_price, p.no_discount,
        (v.status = 'ACTIVE' AND p.status = 'ACTIVE' AND v.deleted_at IS NULL AND p.deleted_at IS NULL) AS is_active,
        (v.deleted_at IS NOT NULL OR p.deleted_at IS NOT NULL) AS is_deleted, v.low_stock_threshold, p.tax_profile_id
        """;

    private const string From = "FROM catalog.product_variants v JOIN catalog.products p ON p.id = v.product_id";

    private const string ActiveOnly = "v.deleted_at IS NULL AND p.deleted_at IS NULL AND v.status = 'ACTIVE' AND p.status = 'ACTIVE'";

    private readonly ScaleBarcodeParser _scale = new(scaleOptions.Value.ToLayout());

    public async Task<SellableVariant?> GetVariantAsync(Guid variantId, CancellationToken cancellationToken = default) =>
        (await session.QuerySingleOrDefaultAsync<Row>($"SELECT {Columns} {From} WHERE v.id = @variantId", new { variantId }, cancellationToken))?.ToModel();

    public async Task<IReadOnlyDictionary<Guid, SellableVariant>> GetVariantsAsync(IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken = default)
    {
        if (variantIds.Count == 0)
        {
            return new Dictionary<Guid, SellableVariant>();
        }

        var rows = await session.QueryAsync<Row>($"SELECT {Columns} {From} WHERE v.id = ANY(@ids)", new { ids = variantIds.ToArray() }, cancellationToken);
        return rows.Select(row => row.ToModel()).ToDictionary(item => item.VariantId);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetCategoryNamesAsync(IReadOnlyCollection<Guid> categoryIds, CancellationToken cancellationToken = default)
    {
        if (categoryIds.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var rows = await session.QueryAsync<CategoryNameRow>("SELECT id, name FROM catalog.categories WHERE id = ANY(@ids)", new { ids = categoryIds.ToArray() }, cancellationToken);
        return rows.ToDictionary(row => row.Id, row => row.Name);
    }

    private sealed class ModifierOptionRow
    {
        public Guid OptionId { get; set; }

        public Guid GroupId { get; set; }

        public string Name { get; set; } = string.Empty;

        public decimal PriceDelta { get; set; }

        public Guid? ConsumesVariantId { get; set; }

        public decimal? ConsumesQuantity { get; set; }

        public bool IsActive { get; set; }
    }

    private sealed class CategoryNameRow
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = string.Empty;
    }

    public async Task<IReadOnlyDictionary<string, SellableVariant>> FindBySkusAsync(IReadOnlyCollection<string> skus, CancellationToken cancellationToken = default)
    {
        if (skus.Count == 0)
        {
            return new Dictionary<string, SellableVariant>();
        }

        var keys = skus.Select(sku => sku.Trim().ToLowerInvariant()).Where(item => item.Length > 0).Distinct().ToArray();
        var rows = await session.QueryAsync<Row>($"SELECT {Columns} {From} WHERE lower(v.sku) = ANY(@keys) AND v.deleted_at IS NULL AND p.deleted_at IS NULL", new { keys }, cancellationToken);
        return rows.Select(row => row.ToModel()).ToDictionary(item => item.Sku.ToLowerInvariant());
    }

    public async Task<IReadOnlyList<Guid>> SearchVariantIdsAsync(string text, int limit, CancellationToken cancellationToken = default)
    {
        var pattern = "%" + text.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
        var ids = await session.QueryAsync<Guid>(
            $"SELECT v.id {From} WHERE v.deleted_at IS NULL AND p.deleted_at IS NULL AND catalog.immutable_unaccent(lower(v.sku || ' ' || p.name || coalesce(' ' || nullif(v.name_suffix, ''), ''))) LIKE catalog.immutable_unaccent(lower(@pattern)) ORDER BY v.sku LIMIT @limit",
            new { pattern, limit },
            cancellationToken);
        return ids.ToList();
    }

    public async Task<CodeLookupOutcome> FindByCodeAsync(string code, CancellationToken cancellationToken = default)
    {
        code = code.Trim();
        if (code.Length == 0)
        {
            return CodeLookupOutcome.NotFound;
        }

        var byBarcode = await ByBarcodeAsync(code, cancellationToken);
        var bySku = (await session.QueryAsync<Row>($"SELECT {Columns} {From} WHERE lower(v.sku) = lower(@code) AND {ActiveOnly}", new { code }, cancellationToken)).ToList();

        if (byBarcode.Count > 0 && bySku.Count > 0 && bySku.Any(skuMatch => byBarcode.All(barcodeMatch => barcodeMatch.Id != skuMatch.Id)))
        {
            return CodeLookupOutcome.Ambiguous;
        }

        if (byBarcode.Count == 1)
        {
            return CodeLookupOutcome.Found(new CodeLookupResult(byBarcode[0].ToModel(), CodeMatch.Barcode, null, null));
        }

        if (byBarcode.Count > 1)
        {
            return CodeLookupOutcome.Ambiguous;
        }

        if (bySku.Count == 1)
        {
            return CodeLookupOutcome.Found(new CodeLookupResult(bySku[0].ToModel(), CodeMatch.Sku, null, null));
        }

        if (scaleOptions.Value.Enabled && _scale.TryParse(code) is { } reading)
        {
            var scaled = await ByBarcodeAsync(reading.ItemKey, cancellationToken);
            if (scaled.Count == 1)
            {
                return CodeLookupOutcome.Found(new CodeLookupResult(scaled[0].ToModel(), CodeMatch.Scale, reading.EmbeddedQuantity, reading.EmbeddedPrice));
            }

            if (scaled.Count > 1)
            {
                return CodeLookupOutcome.Ambiguous;
            }
        }

        return CodeLookupOutcome.NotFound;
    }

    public Task<IReadOnlyList<ModifierGroupInfo>> GetProductModifierGroupsAsync(Guid productId, CancellationToken cancellationToken = default) =>
        ModifierGroupReader.LoadInfoAsync(session, productId, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, ModifierOptionInfo>> GetModifierOptionsAsync(IReadOnlyCollection<Guid> optionIds, CancellationToken cancellationToken = default)
    {
        if (optionIds.Count == 0)
        {
            return new Dictionary<Guid, ModifierOptionInfo>();
        }

        var rows = await session.QueryAsync<ModifierOptionRow>(
            """
            SELECT o.id AS option_id, o.group_id, o.name, o.price_delta, o.consumes_variant_id, o.consumes_quantity,
                   (o.status = 'ACTIVE' AND g.status = 'ACTIVE') AS is_active
              FROM catalog.modifier_options o JOIN catalog.modifier_groups g ON g.id = o.group_id
             WHERE o.id = ANY(@ids)
            """,
            new { ids = optionIds.ToArray() },
            cancellationToken);
        return rows.ToDictionary(row => row.OptionId, row => new ModifierOptionInfo(row.OptionId, row.GroupId, row.Name, row.PriceDelta, row.ConsumesVariantId, row.ConsumesQuantity, row.IsActive));
    }

    private async Task<List<Row>> ByBarcodeAsync(string code, CancellationToken cancellationToken) =>
        (await session.QueryAsync<Row>(
            $"SELECT {Columns} {From} JOIN catalog.variant_barcodes b ON b.variant_id = v.id WHERE b.code = @code AND {ActiveOnly}",
            new { code },
            cancellationToken)).ToList();

    private sealed class Row
    {
        public Guid Id { get; set; }

        public Guid ProductId { get; set; }

        public Guid? CategoryId { get; set; }

        public string Sku { get; set; } = string.Empty;

        public string DisplayName { get; set; } = string.Empty;

        public decimal Price { get; set; }

        public decimal Cost { get; set; }

        public bool TrackStock { get; set; }

        public string SellBy { get; set; } = string.Empty;

        public string Uom { get; set; } = string.Empty;

        public bool AllowNegativeStock { get; set; }

        public bool AllowZeroPrice { get; set; }

        public bool NoDiscount { get; set; }

        public bool IsActive { get; set; }

        public bool IsDeleted { get; set; }

        public decimal? LowStockThreshold { get; set; }

        public Guid? TaxProfileId { get; set; }

        public SellableVariant ToModel() => new(
            Id, ProductId, CategoryId, Sku, DisplayName, Price, Cost, TrackStock, CatalogSql.ParseSellBy(SellBy), Uom,
            AllowNegativeStock, AllowZeroPrice, NoDiscount, IsActive, IsDeleted, LowStockThreshold, TaxProfileId);
    }
}
