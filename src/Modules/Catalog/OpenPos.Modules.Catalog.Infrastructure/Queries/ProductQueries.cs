// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.RegularExpressions;
using Dapper;
using OpenPos.Application.Abstractions.Pagination;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Catalog.Application.Abstractions;
using OpenPos.Modules.Catalog.Application.Products;
using OpenPos.Modules.Catalog.Domain;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Catalog.Infrastructure.Queries;

internal sealed record ProductPosition(string Name, Guid Id);

/// <summary>Shared SQL pieces and row mapping of the catalog read side.</summary>
internal static partial class CatalogSql
{
    public const string ProductColumns =
        """
        p.id, p.category_id, p.name, p.description, p.brand, p.tax_profile_id, p.track_stock, p.sell_by, p.uom, p.allow_zero_price,
        p.allow_negative_stock, p.no_discount, p.image_asset_id, p.status, p.updated_at, p.version,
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
        var words = Word().Matches(text.ToLowerInvariant()).Select(m => m.Value).Take(8).ToList();
        return words.Count == 0 ? null : string.Join(" & ", words.Select(w => w + ":*"));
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
    public async Task<ProductDto?> GetAsync(Guid productId, CancellationToken cancellationToken)
    {
        var row = await session.QuerySingleOrDefaultAsync<ProductRow>(
            $"SELECT {CatalogSql.ProductColumns} {CatalogSql.ProductFrom} WHERE p.id = @productId AND p.deleted_at IS NULL",
            new { productId },
            cancellationToken);
        return row is null ? null : row.ToDto(await BarcodesAsync([row.VariantId], cancellationToken) is var map && map.TryGetValue(row.VariantId, out var list) ? list : []);
    }

    public async Task<CursorPage<ProductDto>> ListAsync(ProductListFilter filter, CancellationToken cancellationToken)
    {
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

        if (CursorCodec.TryDecode<ProductPosition>(filter.Cursor, out var position))
        {
            where.Add("(lower(p.name), p.id) > (@cursorName, @cursorId)");
            parameters.Add("cursorName", position.Name);
            parameters.Add("cursorId", position.Id);
        }

        parameters.Add("limit", filter.Limit + 1);
        var rows = (await session.QueryAsync<ProductRow>(
            $"SELECT {CatalogSql.ProductColumns} {CatalogSql.ProductFrom} WHERE {string.Join(" AND ", where)} ORDER BY lower(p.name), p.id LIMIT @limit",
            parameters,
            cancellationToken)).ToList();

        var page = rows.Take(filter.Limit).ToList();
        var barcodes = await BarcodesAsync(page.Select(r => r.VariantId).ToList(), cancellationToken);
        var data = page.Select(r => r.ToDto(barcodes.TryGetValue(r.VariantId, out var list) ? list : [])).ToList();
        var next = rows.Count > filter.Limit ? CursorCodec.Encode(new ProductPosition(page[^1].Name.ToLowerInvariant(), page[^1].Id)) : null;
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

    public async Task<CursorPage<PriceHistoryDto>> PriceHistoryAsync(Guid variantId, int limit, string? cursor, CancellationToken cancellationToken)
    {
        var parameters = new DynamicParameters(new { variantId, limit = limit + 1 });
        var keyset = string.Empty;
        if (CursorCodec.TryDecode<HistoryPosition>(cursor, out var position))
        {
            keyset = "AND (changed_at, id) < (@at, @id)";
            parameters.Add("at", position.At.UtcDateTime);
            parameters.Add("id", position.Id);
        }

        var rows = (await session.QueryAsync<HistoryRow>(
            $"""
            SELECT id, variant_id, old_price, new_price, old_cost, new_cost, changed_by, changed_at, reason
              FROM catalog.price_history WHERE variant_id = @variantId {keyset}
             ORDER BY changed_at DESC, id DESC LIMIT @limit
            """,
            parameters,
            cancellationToken)).ToList();
        var page = rows.Take(limit).Select(r => new PriceHistoryDto(r.Id, r.VariantId, r.OldPrice, r.NewPrice, r.OldCost, r.NewCost, r.ChangedBy, CatalogSql.Utc(r.ChangedAt), r.Reason)).ToList();
        var next = rows.Count > limit ? CursorCodec.Encode(new HistoryPosition(page[^1].ChangedAt, page[^1].Id)) : null;
        return new CursorPage<PriceHistoryDto>(page, next);
    }

    private async Task<Dictionary<Guid, IReadOnlyList<BarcodeDto>>> BarcodesAsync(IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken)
    {
        var rows = await session.QueryAsync<(Guid VariantId, string Code, string Symbology)>(
            "SELECT variant_id AS VariantId, code AS Code, symbology AS Symbology FROM catalog.variant_barcodes WHERE variant_id = ANY(@ids) ORDER BY created_at, code",
            new { ids = variantIds.ToArray() },
            cancellationToken);
        return rows.GroupBy(r => r.VariantId).ToDictionary(g => g.Key, g => (IReadOnlyList<BarcodeDto>)[.. g.Select(r => new BarcodeDto(r.Code, r.Symbology))]);
    }

    private sealed record HistoryPosition(DateTimeOffset At, Guid Id);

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
