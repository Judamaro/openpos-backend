// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Catalog.Application.Abstractions;
using OpenPos.Modules.Catalog.Domain;
using OpenPos.SharedKernel.Domain;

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
        foreach (var entry in db.ChangeTracker.Entries().Where(e => e.Entity is not ImportJob).ToList())
        {
            entry.State = EntityState.Detached;
        }
    }
}

internal sealed class TaxRateRepository(CatalogDbContext db, IDbSession session) : ITaxRateRepository
{
    public void Add(TaxRate rate) => db.TaxRates.Add(rate);

    public void Remove(TaxRate rate) => db.TaxRates.Remove(rate);

    public Task<TaxRate?> GetAsync(Guid id, CancellationToken cancellationToken) => db.TaxRates.SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<TaxRate>> ListAsync(CancellationToken cancellationToken) =>
        await db.TaxRates.OrderBy(r => r.Name).ThenBy(r => r.ValidFrom).ToListAsync(cancellationToken);

    public async Task<bool> IsInAnyProfileAsync(Guid rateId, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM catalog.tax_profile_rates WHERE rate_id = @rateId)", new { rateId }, cancellationToken);
}

internal sealed class TaxProfileRepository(CatalogDbContext db, IDbSession session) : ITaxProfileRepository
{
    public void Add(TaxProfile profile) => db.TaxProfiles.Add(profile);

    public void Remove(TaxProfile profile) => db.TaxProfiles.Remove(profile);

    public Task<TaxProfile?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.TaxProfiles.Include(p => p.Rates).SingleOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<TaxProfile>> ListAsync(CancellationToken cancellationToken) =>
        await db.TaxProfiles.Include(p => p.Rates).OrderBy(p => p.Name).ToListAsync(cancellationToken);

    public Task<TaxProfile?> GetDefaultAsync(CancellationToken cancellationToken) =>
        db.TaxProfiles.Include(p => p.Rates).SingleOrDefaultAsync(p => p.IsDefault, cancellationToken);

    public async Task ClearDefaultExceptAsync(Guid exceptId, CancellationToken cancellationToken)
    {
        await session.ExecuteAsync("UPDATE catalog.tax_profiles SET is_default = false WHERE is_default AND id <> @exceptId", new { exceptId }, cancellationToken);
        foreach (var tracked in db.TaxProfiles.Local.Where(p => p.Id != exceptId && p.IsDefault))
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

    public Task<Category?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Categories.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Category>> ListAsync(CancellationToken cancellationToken) =>
        await db.Categories.OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(cancellationToken);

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

    public Task<Product?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Products.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<ProductVariant?> GetDefaultVariantAsync(Guid productId, CancellationToken cancellationToken) =>
        db.Variants.Include(v => v.Barcodes).SingleOrDefaultAsync(v => v.ProductId == productId && v.IsDefault, cancellationToken);

    public async Task<(ProductVariant Variant, Product Product)?> GetVariantAsync(Guid variantId, CancellationToken cancellationToken)
    {
        var variant = await db.Variants.Include(v => v.Barcodes).SingleOrDefaultAsync(v => v.Id == variantId, cancellationToken);
        var product = variant is null ? null : await db.Products.SingleOrDefaultAsync(p => p.Id == variant.ProductId, cancellationToken);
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
        var variants = await db.Variants.Include(v => v.Barcodes).Where(v => ids.Contains(v.Id)).ToListAsync(cancellationToken);
        var productIds = variants.Select(v => v.ProductId).Distinct().ToList();
        var products = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, cancellationToken);
        return [.. variants.Where(v => products.ContainsKey(v.ProductId)).Select(v => (products[v.ProductId], v))];
    }
}

internal sealed class ImportJobRepository(CatalogDbContext db) : IImportJobRepository
{
    public void Add(ImportJob job) => db.ImportJobs.Add(job);

    public Task<ImportJob?> GetAsync(Guid id, CancellationToken cancellationToken) => db.ImportJobs.SingleOrDefaultAsync(j => j.Id == id, cancellationToken);
}
