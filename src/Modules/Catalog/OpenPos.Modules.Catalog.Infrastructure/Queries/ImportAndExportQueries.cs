// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Queries;

internal sealed class ProductImportLookups(IDbSession session) : IProductImportLookups
{
    public async Task<IReadOnlyDictionary<string, ExistingVariant>> GetBySkusAsync(IReadOnlyCollection<string> skus, CancellationToken cancellationToken)
    {
        var rows = (await session.QueryAsync<Row>(
            """
            SELECT v.id AS variant_id, p.id AS product_id, v.sku, p.name, p.category_id, p.tax_profile_id, p.track_stock, p.sell_by, p.uom,
                   p.allow_zero_price, v.price, v.cost, v.low_stock_threshold, p.status
              FROM catalog.product_variants v JOIN catalog.products p ON p.id = v.product_id
             WHERE lower(v.sku) = ANY(@skus) AND v.deleted_at IS NULL AND p.deleted_at IS NULL
            """,
            new { skus = skus.Select(sku => sku.ToLowerInvariant()).ToArray() },
            cancellationToken)).ToList();

        var barcodes = (await session.QueryAsync<(Guid VariantId, string Code)>(
            "SELECT variant_id AS VariantId, code AS Code FROM catalog.variant_barcodes WHERE variant_id = ANY(@ids)",
            new { ids = rows.Select(row => row.VariantId).ToArray() },
            cancellationToken)).ToLookup(item => item.VariantId, item => item.Code);

        return rows.ToDictionary(
            row => row.Sku,
            row => new ExistingVariant(
                row.VariantId, row.ProductId, row.Sku, row.Name, row.CategoryId, row.TaxProfileId, row.TrackStock, CatalogSql.ParseSellBy(row.SellBy), row.Uom,
                row.AllowZeroPrice, row.Price, row.Cost, row.LowStockThreshold, CatalogSql.ParseStatus(row.Status), [.. barcodes[row.VariantId]]),
            StringComparer.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlyList<BarcodeOwner>> GetBarcodeOwnersAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken) =>
        (await session.QueryAsync<BarcodeOwner>(
            """
            SELECT b.code AS Code, v.id AS VariantId, v.sku AS Sku
              FROM catalog.variant_barcodes b JOIN catalog.product_variants v ON v.id = b.variant_id
             WHERE b.code = ANY(@codes) AND v.deleted_at IS NULL
            """,
            new { codes = codes.ToArray() },
            cancellationToken)).ToList();

    public async Task<IReadOnlyDictionary<string, Guid>> GetTaxProfileIdsByNameAsync(CancellationToken cancellationToken)
    {
        var rows = await session.QueryAsync<(string Name, Guid Id)>("SELECT name AS Name, id AS Id FROM catalog.tax_profiles", cancellationToken: cancellationToken);
        return rows.GroupBy(row => row.Name.ToLowerInvariant()).ToDictionary(group => group.Key, group => group.First().Id);
    }

    public async Task<IReadOnlyList<CategoryRef>> GetCategoriesAsync(CancellationToken cancellationToken) =>
        (await session.QueryAsync<CategoryRef>("SELECT id AS Id, parent_id AS ParentId, name AS Name FROM catalog.categories WHERE deleted_at IS NULL", cancellationToken: cancellationToken)).ToList();

    private sealed class Row
    {
        public Guid VariantId { get; set; }

        public Guid ProductId { get; set; }

        public string Sku { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public Guid? CategoryId { get; set; }

        public Guid? TaxProfileId { get; set; }

        public bool TrackStock { get; set; }

        public string SellBy { get; set; } = string.Empty;

        public string Uom { get; set; } = string.Empty;

        public bool AllowZeroPrice { get; set; }

        public decimal Price { get; set; }

        public decimal Cost { get; set; }

        public decimal? LowStockThreshold { get; set; }

        public string Status { get; set; } = string.Empty;

        public string Options { get; set; } = string.Empty;
    }
}

internal sealed class ProductExportReader(IDbSession session) : IProductExportReader
{
    public async IAsyncEnumerable<ProductExportRow> StreamAsync(ItemStatus? status, Guid? categoryId, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var categories = (await session.QueryAsync<CategoryRef>("SELECT id AS Id, parent_id AS ParentId, name AS Name FROM catalog.categories", cancellationToken: cancellationToken)).ToList();
        var tree = new CategoryTree(categories);
        var profiles = (await session.QueryAsync<(Guid Id, string Name)>("SELECT id AS Id, name AS Name FROM catalog.tax_profiles", cancellationToken: cancellationToken)).ToDictionary(item => item.Id, item => item.Name);

        var where = new List<string> { "v.deleted_at IS NULL", "p.deleted_at IS NULL" };
        var parameters = new DynamicParameters();
        if (status is { } s)
        {
            where.Add("p.status = @status");
            parameters.Add("status", s == ItemStatus.Archived ? "ARCHIVED" : "ACTIVE");
        }

        if (categoryId is { } category)
        {
            where.Add($"p.category_id IN {CatalogSql.CategorySubtree}");
            parameters.Add("category", category);
        }

        var sql =
            $"""
            SELECT v.sku AS Sku, p.name AS Name, p.category_id AS CategoryId,
                   coalesce((SELECT string_agg(b.code, '|' ORDER BY b.created_at, b.code) FROM catalog.variant_barcodes b WHERE b.variant_id = v.id), '') AS Barcode,
                   v.price AS Price, v.cost AS Cost, p.tax_profile_id AS TaxProfileId, p.track_stock AS TrackStock, p.sell_by AS SellBy,
                   p.uom AS Uom, v.low_stock_threshold AS LowStockThreshold, p.status AS Status,
                   coalesce((SELECT string_agg(o.name || '=' || ov.value, ';' ORDER BY o.position) FROM catalog.variant_option_values vov JOIN catalog.product_options o ON o.id = vov.option_id JOIN catalog.product_option_values ov ON ov.id = vov.value_id WHERE vov.variant_id = v.id), '') AS Options
              FROM catalog.product_variants v JOIN catalog.products p ON p.id = v.product_id
             WHERE {string.Join(" AND ", where)}
             ORDER BY lower(v.sku)
            """;

        await foreach (var row in session.Connection.QueryUnbufferedAsync<ExportDbRow>(sql, parameters, session.Transaction).WithCancellation(cancellationToken))
        {
            yield return new ProductExportRow(
                row.Sku,
                row.Name,
                row.CategoryId is { } id && tree.Contains(id) ? tree.PathOf(id) : string.Empty,
                row.Barcode,
                row.Price,
                row.Cost,
                row.TaxProfileId is { } profile && profiles.TryGetValue(profile, out var name) ? name : string.Empty,
                row.TrackStock,
                row.SellBy,
                row.Uom,
                row.LowStockThreshold,
                row.Status,
                row.Options);
        }
    }

    private sealed class ExportDbRow
    {
        public string Sku { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public Guid? CategoryId { get; set; }

        public string Barcode { get; set; } = string.Empty;

        public decimal Price { get; set; }

        public decimal Cost { get; set; }

        public Guid? TaxProfileId { get; set; }

        public bool TrackStock { get; set; }

        public string SellBy { get; set; } = string.Empty;

        public string Uom { get; set; } = string.Empty;

        public decimal? LowStockThreshold { get; set; }

        public string Status { get; set; } = string.Empty;

        public string Options { get; set; } = string.Empty;
    }
}
