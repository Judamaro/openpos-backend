// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure.Queries;

/// <summary>Dapper reads of the suppliers and their products. Variant data (SKU, name) comes from <see cref="ICatalogReader"/>.</summary>
/// <param name="session">The shared database session (Dapper).</param>
/// <param name="catalog">Reads variant data from the Catalog module.</param>
internal sealed class SupplierQueries(IDbSession session, ICatalogReader catalog) : ISupplierQueries
{
    /// <summary>The sorts of <c>GET /suppliers</c>: by name (default) or creation time.</summary>
    public static readonly SortDefinition<SupplierRow> SupplierSort = new(
        [
            new("name", "lower(name)", SortType.Text, row => row.Name.ToLowerInvariant()),
            new("created_at", "created_at", SortType.Timestamp, row => row.CreatedAt),
        ],
        new("id", "id", SortType.Guid, row => row.Id),
        "name");

    /// <summary>The sorts of <c>GET /suppliers/{id}/products</c>: by the instant the relation was created (default).</summary>
    public static readonly SortDefinition<ProductRow> ProductSort = new(
        [new("created_at", "created_at", SortType.Timestamp, row => row.CreatedAt)],
        new("id", "id", SortType.Guid, row => row.Id),
        "created_at");

    private const string SupplierSql =
        "SELECT id, name, tax_id, code, email, phone_e164, payment_terms_days, notes, status, created_at, updated_at, version FROM purchasing.suppliers";

    private const string ProductSql =
        "SELECT id, supplier_id, variant_id, supplier_sku, last_cost, last_cost_at, is_preferred, created_at, version FROM purchasing.supplier_products";

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static DateTimeOffset? Utc(DateTime? value) => value is { } moment ? Utc(moment) : null;

    /// <inheritdoc />
    public async Task<Result<CursorPage<SupplierDto>>> ListAsync(string? q, string? status, int limit, string? cursor, string? sort, CancellationToken cancellationToken)
    {
        Result<SortPlan<SupplierRow>> planned = SupplierSort.Prepare(sort, cursor);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var plan = planned.Value;
        var pattern = q is null ? null : "%" + q.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
        var taxPattern = Supplier.NormalizeTaxId(q) is { } normalized
            ? "%" + normalized.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%"
            : null;
        var parameters = new DynamicParameters(new { pattern, taxPattern, status, take = limit + 1 });
        parameters.AddDynamicParams(plan.Keyset.Parameters);
        var rows = (await session.QueryAsync<SupplierRow>(
            $"""
            {SupplierSql}
            WHERE (@pattern::text IS NULL OR name ILIKE @pattern OR code ILIKE @pattern OR tax_id ILIKE @pattern OR tax_id_normalized ILIKE @taxPattern)
              AND (@status::text IS NULL OR status = @status)
              AND {plan.Keyset.Sql}
            ORDER BY {plan.OrderBy}
            LIMIT @take
            """,
            parameters,
            cancellationToken)).ToList();
        var page = rows.Take(limit).ToList();
        var next = rows.Count > limit ? plan.EncodeCursor(page[^1]) : null;
        return new CursorPage<SupplierDto>([.. page.Select(ToDto)], next);
    }

    /// <inheritdoc />
    public async Task<SupplierDto?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        await session.QuerySingleOrDefaultAsync<SupplierRow>($"{SupplierSql} WHERE id = @id", new { id }, cancellationToken) is { } row ? ToDto(row) : null;

    /// <inheritdoc />
    public async Task<Result<CursorPage<SupplierProductDto>>> ListProductsAsync(Guid supplierId, int limit, string? cursor, string? sort, CancellationToken cancellationToken)
    {
        Result<SortPlan<ProductRow>> planned = ProductSort.Prepare(sort, cursor);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var plan = planned.Value;
        var parameters = new DynamicParameters(new { supplierId, take = limit + 1 });
        parameters.AddDynamicParams(plan.Keyset.Parameters);
        var rows = (await session.QueryAsync<ProductRow>(
            $"""
            {ProductSql}
            WHERE supplier_id = @supplierId AND {plan.Keyset.Sql}
            ORDER BY {plan.OrderBy}
            LIMIT @take
            """,
            parameters,
            cancellationToken)).ToList();
        var page = rows.Take(limit).ToList();
        var next = rows.Count > limit ? plan.EncodeCursor(page[^1]) : null;
        return new CursorPage<SupplierProductDto>(await ToProductDtosAsync(page, cancellationToken), next);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SupplierProductDto>> GetProductsAsync(Guid supplierId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken)
    {
        var ids = variantIds.ToArray();
        var rows = (await session.QueryAsync<ProductRow>(
            $"{ProductSql} WHERE supplier_id = @supplierId AND variant_id = ANY(@ids) ORDER BY created_at, id",
            new { supplierId, ids },
            cancellationToken)).ToList();
        return await ToProductDtosAsync(rows, cancellationToken);
    }

    private static SupplierDto ToDto(SupplierRow row) =>
        new(row.Id, row.Name, row.TaxId, row.Code, row.Email, row.PhoneE164, row.PaymentTermsDays, row.Notes, row.Status, Utc(row.CreatedAt), Utc(row.UpdatedAt), row.Version);

    private async Task<IReadOnlyList<SupplierProductDto>> ToProductDtosAsync(List<ProductRow> rows, CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var variants = await catalog.GetVariantsAsync([.. rows.Select(row => row.VariantId).Distinct()], cancellationToken);
        return
        [
            .. rows.Select(row => new SupplierProductDto(
                row.Id,
                row.SupplierId,
                row.VariantId,
                variants.GetValueOrDefault(row.VariantId)?.Sku ?? string.Empty,
                variants.GetValueOrDefault(row.VariantId)?.DisplayName ?? string.Empty,
                row.SupplierSku,
                row.LastCost,
                Utc(row.LastCostAt),
                row.IsPreferred,
                row.Version)),
        ];
    }

    internal sealed class SupplierRow
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string? TaxId { get; set; }

        public string? Code { get; set; }

        public string? Email { get; set; }

        public string? PhoneE164 { get; set; }

        public int PaymentTermsDays { get; set; }

        public string? Notes { get; set; }

        public string Status { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; }

        public DateTime UpdatedAt { get; set; }

        public int Version { get; set; }
    }

    internal sealed class ProductRow
    {
        public Guid Id { get; set; }

        public Guid SupplierId { get; set; }

        public Guid VariantId { get; set; }

        public string? SupplierSku { get; set; }

        public decimal? LastCost { get; set; }

        public DateTime? LastCostAt { get; set; }

        public bool IsPreferred { get; set; }

        public DateTime CreatedAt { get; set; }

        public int Version { get; set; }
    }
}
