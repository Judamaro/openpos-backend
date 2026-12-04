// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Repositories;

internal sealed class CatalogUnitOfWork(CatalogDbContext db) : ICatalogUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public void SetExpectedVersion<TEntity>(TEntity entity, int expectedVersion)
        where TEntity : class, IVersioned => db.SetExpectedVersion(entity, expectedVersion);

    public void Touch<TEntity>(TEntity entity)
        where TEntity : class
    {
        var entry = db.Entry(entity);
        if (entry.State == EntityState.Unchanged)
        {
            entry.Property(nameof(IAuditable.UpdatedAt)).IsModified = true;
        }
    }

    /// <summary>Detaches everything except import jobs, which the caller keeps updating after the batches.</summary>
    public void ClearTracking()
    {
        foreach (var entry in db.ChangeTracker.Entries().Where(entry => entry.Entity is not ImportJob).ToList())
        {
            entry.State = EntityState.Detached;
        }
    }
}

internal sealed class TaxRateRepository(CatalogDbContext db, IDbSession session) : ITaxRateRepository
{
    public void Add(TaxRate rate) => db.TaxRates.Add(rate);

    public void Remove(TaxRate rate) => db.TaxRates.Remove(rate);

    public Task<TaxRate?> GetAsync(Guid id, CancellationToken cancellationToken) => db.TaxRates.SingleOrDefaultAsync(taxRate => taxRate.Id == id, cancellationToken);

    public async Task<IReadOnlyList<TaxRate>> ListAsync(CancellationToken cancellationToken) =>
        await db.TaxRates.OrderBy(taxRate => taxRate.Name).ThenBy(row => row.ValidFrom).ToListAsync(cancellationToken);

    public async Task<bool> IsInAnyProfileAsync(Guid rateId, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM catalog.tax_profile_rates WHERE rate_id = @rateId)", new { rateId }, cancellationToken);
}

internal sealed class TaxProfileRepository(CatalogDbContext db, IDbSession session) : ITaxProfileRepository
{
    public void Add(TaxProfile profile) => db.TaxProfiles.Add(profile);

    public void Remove(TaxProfile profile) => db.TaxProfiles.Remove(profile);

    public Task<TaxProfile?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.TaxProfiles.Include(taxProfile => taxProfile.Rates).SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

    public async Task<IReadOnlyList<TaxProfile>> ListAsync(CancellationToken cancellationToken) =>
        await db.TaxProfiles.Include(taxProfile => taxProfile.Rates).OrderBy(item => item.Name).ToListAsync(cancellationToken);

    public Task<TaxProfile?> GetDefaultAsync(CancellationToken cancellationToken) =>
        db.TaxProfiles.Include(taxProfile => taxProfile.Rates).SingleOrDefaultAsync(item => item.IsDefault, cancellationToken);

    public async Task ClearDefaultExceptAsync(Guid exceptId, CancellationToken cancellationToken)
    {
        await session.ExecuteAsync("UPDATE catalog.tax_profiles SET is_default = false WHERE is_default AND id <> @exceptId", new { exceptId }, cancellationToken);
        foreach (var tracked in db.TaxProfiles.Local.Where(taxProfile => taxProfile.Id != exceptId && taxProfile.IsDefault))
        {
            tracked.LoseDefault();
            db.Entry(tracked).State = EntityState.Unchanged;
        }
    }

    public async Task<bool> IsInUseAsync(Guid profileId, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM catalog.categories WHERE tax_profile_id = @profileId) OR EXISTS (SELECT 1 FROM catalog.products WHERE tax_profile_id = @profileId)",
            new { profileId },
            cancellationToken);

    public async Task<bool> ExistsAsync(Guid profileId, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM catalog.tax_profiles WHERE id = @profileId)", new { profileId }, cancellationToken);

    public async Task<bool> IsActiveAsync(Guid profileId, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM catalog.tax_profiles WHERE id = @profileId AND status = 'ACTIVE')", new { profileId }, cancellationToken);
}

internal sealed class CategoryRepository(CatalogDbContext db, IDbSession session) : ICategoryRepository
{
    public void Add(Category category) => db.Categories.Add(category);

    public Task<Category?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Categories.SingleOrDefaultAsync(category => category.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Category>> ListAsync(CancellationToken cancellationToken) =>
        await db.Categories.OrderBy(category => category.SortOrder).ThenBy(item => item.Name).ToListAsync(cancellationToken);

    public async Task<bool> HasChildrenAsync(Guid id, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM catalog.categories WHERE parent_id = @id AND deleted_at IS NULL)", new { id }, cancellationToken);

    public async Task<bool> HasActiveProductsAsync(Guid id, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM catalog.products WHERE category_id = @id AND deleted_at IS NULL AND status = 'ACTIVE')",
            new { id },
            cancellationToken);
}

internal sealed class SkuSequence(IDbSession session) : ISkuSequence
{
    public async Task<long> NextAsync(string prefix, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<long>(
            """
            INSERT INTO catalog.sku_sequences (prefix, last_value) VALUES (@prefix, 1)
            ON CONFLICT (prefix) DO UPDATE SET last_value = catalog.sku_sequences.last_value + 1
            RETURNING last_value
            """,
            new { prefix },
            cancellationToken);
}

internal sealed class ProductRepository(CatalogDbContext db, IDbSession session) : IProductRepository
{
    public void Add(Product product, ProductVariant variant)
    {
        db.Products.Add(product);
        db.Variants.Add(variant);
    }

    public void AddPriceHistory(PriceHistoryEntry entry) => db.PriceHistory.Add(entry);

    public Task<Product?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Products.SingleOrDefaultAsync(product => product.Id == id, cancellationToken);

    public Task<ProductVariant?> GetDefaultVariantAsync(Guid productId, CancellationToken cancellationToken) =>
        db.Variants.Include(variant => variant.Barcodes).SingleOrDefaultAsync(item => item.ProductId == productId && item.IsDefault, cancellationToken);

    public async Task<(ProductVariant Variant, Product Product)?> GetVariantAsync(Guid variantId, CancellationToken cancellationToken)
    {
        var variant = await db.Variants.Include(variant => variant.Barcodes).SingleOrDefaultAsync(item => item.Id == variantId, cancellationToken);
        var product = variant is null ? null : await db.Products.SingleOrDefaultAsync(product => product.Id == variant.ProductId, cancellationToken);
        return variant is null || product is null ? null : (variant, product);
    }

    public async Task<bool> SkuExistsAsync(string sku, Guid? exceptVariantId, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM catalog.product_variants WHERE lower(sku) = lower(@sku) AND deleted_at IS NULL AND (@except::uuid IS NULL OR id <> @except::uuid))",
            new { sku, except = exceptVariantId },
            cancellationToken);

    public async Task<IReadOnlyList<BarcodeOwner>> FindBarcodeOwnersAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken) =>
        (await session.QueryAsync<BarcodeOwner>(
            """
            SELECT b.code AS Code, v.id AS VariantId, v.sku AS Sku
              FROM catalog.variant_barcodes b JOIN catalog.product_variants v ON v.id = b.variant_id
             WHERE b.code = ANY(@codes) AND v.deleted_at IS NULL
            """,
            new { codes = codes.ToArray() },
            cancellationToken)).ToList();

    public async Task<IReadOnlyList<(Product Product, ProductVariant Variant)>> GetByVariantIdsAsync(IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken)
    {
        if (variantIds.Count == 0)
        {
            return [];
        }

        var ids = variantIds.ToList();
        var variants = await db.Variants.Include(variant => variant.Barcodes).Where(item => ids.Contains(item.Id)).ToListAsync(cancellationToken);
        var productIds = variants.Select(variant => variant.ProductId).Distinct().ToList();
        var products = await db.Products.Where(product => productIds.Contains(product.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        return [.. variants.Where(variant => products.ContainsKey(variant.ProductId)).Select(item => (products[item.ProductId], item))];
    }

    public async Task<bool> LockAsync(Guid productId, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM (SELECT id FROM catalog.products WHERE id = @productId AND deleted_at IS NULL FOR UPDATE) locked)",
            new { productId },
            cancellationToken);

    public async Task<Guid?> FindProductIdOfVariantAsync(Guid variantId, CancellationToken cancellationToken) =>
        await session.QuerySingleOrDefaultAsync<Guid?>("SELECT product_id FROM catalog.product_variants WHERE id = @variantId AND deleted_at IS NULL", new { variantId }, cancellationToken);

    public async Task<IReadOnlyList<ProductOption>> GetOptionsAsync(Guid productId, CancellationToken cancellationToken) =>
        await db.ProductOptions.Include(option => option.Values).Where(option => option.ProductId == productId).OrderBy(option => option.Position).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ProductVariant>> GetVariantsAsync(Guid productId, CancellationToken cancellationToken) =>
        await db.Variants.Include(variant => variant.Barcodes).Include(variant => variant.OptionValues)
            .Where(variant => variant.ProductId == productId)
            .OrderByDescending(variant => variant.IsDefault).ThenBy(variant => variant.CreatedAt).ThenBy(variant => variant.Id)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

    public void AddVariant(ProductVariant variant) => db.Variants.Add(variant);

    public void AddOptions(IEnumerable<ProductOption> options) => db.ProductOptions.AddRange(options);

    public void RemoveOptions(IEnumerable<ProductOption> options) => db.ProductOptions.RemoveRange(options);

    public void RemoveOptionValues(IEnumerable<ProductOptionValue> values) => db.ProductOptionValues.RemoveRange(values);
}

internal sealed class ModifierGroupRepository(CatalogDbContext db, IDbSession session) : IModifierGroupRepository
{
    public void Add(ModifierGroup group) => db.ModifierGroups.Add(group);

    public void AddOptions(IEnumerable<ModifierOption> options) => db.ModifierOptions.AddRange(options);

    public void AddAssignments(IEnumerable<ProductModifierGroup> assignments) => db.ProductModifierGroups.AddRange(assignments);

    public void RemoveAssignments(IEnumerable<ProductModifierGroup> assignments) => db.ProductModifierGroups.RemoveRange(assignments);

    public Task<ModifierGroup?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.ModifierGroups.Include(group => group.Options).SingleOrDefaultAsync(group => group.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ModifierGroup>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var keys = ids.ToList();
        return await db.ModifierGroups.Include(group => group.Options).Where(group => keys.Contains(group.Id)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ModifierGroup>> ListAsync(ItemStatus? status, CancellationToken cancellationToken)
    {
        var query = db.ModifierGroups.Include(group => group.Options).AsQueryable();
        if (status is { } value)
        {
            query = query.Where(group => group.Status == value);
        }

        return await query.OrderBy(group => group.Name).ThenBy(group => group.Id).AsSplitQuery().ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ProductModifierGroup>> GetAssignmentsAsync(Guid productId, CancellationToken cancellationToken) =>
        await db.ProductModifierGroups.Where(item => item.ProductId == productId).OrderBy(item => item.SortOrder).ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, ConsumableVariant>> GetConsumableVariantsAsync(IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken) =>
        (await session.QueryAsync<ConsumableVariant>(
            """
            SELECT v.id AS VariantId, p.track_stock AS TrackStock,
                   EXISTS (SELECT 1 FROM catalog.product_modifier_groups pg WHERE pg.product_id = p.id) AS ProductHasModifierGroups
              FROM catalog.product_variants v JOIN catalog.products p ON p.id = v.product_id
             WHERE v.id = ANY(@ids) AND v.deleted_at IS NULL AND p.deleted_at IS NULL
            """,
            new { ids = variantIds.ToArray() },
            cancellationToken)).ToDictionary(row => row.VariantId);

    public async Task<bool> IsProductConsumedAsync(Guid productId, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<bool>(
            """
            SELECT EXISTS (
                SELECT 1 FROM catalog.modifier_options o
                  JOIN catalog.modifier_groups g ON g.id = o.group_id AND g.status = 'ACTIVE'
                  JOIN catalog.product_variants v ON v.id = o.consumes_variant_id
                 WHERE o.status = 'ACTIVE' AND v.product_id = @productId)
            """,
            new { productId },
            cancellationToken);

    public async Task TouchProductsAsync(Guid groupId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await session.ExecuteAsync(
            "UPDATE catalog.products SET updated_at = @now WHERE id IN (SELECT product_id FROM catalog.product_modifier_groups WHERE group_id = @groupId)",
            new { groupId, now },
            cancellationToken);
}

internal sealed class ImportJobRepository(CatalogDbContext db) : IImportJobRepository
{
    public void Add(ImportJob job) => db.ImportJobs.Add(job);

    public Task<ImportJob?> GetAsync(Guid id, CancellationToken cancellationToken) => db.ImportJobs.SingleOrDefaultAsync(importJob => importJob.Id == id, cancellationToken);
}
