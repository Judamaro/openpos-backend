// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Catalog.Contracts;
using OpenPos.Modules.Catalog.Domain;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>Persistence port: flushes tracked aggregates inside the request transaction.</summary>
public interface ICatalogUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Records the version the client saw (<c>If-Match</c>); a stale value fails the save with VERSION_MISMATCH.</summary>
    void SetExpectedVersion<TEntity>(TEntity entity, int expectedVersion)
        where TEntity : class, IVersioned;

    /// <summary>Marks an aggregate as modified although only its children changed, so its version (ETag) moves.</summary>
    void Touch<TEntity>(TEntity entity)
        where TEntity : class;

    /// <summary>Drops tracked entities (between import batches).</summary>
    void ClearTracking();
}

public interface ITaxRateRepository
{
    void Add(TaxRate rate);

    void Remove(TaxRate rate);

    Task<TaxRate?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<TaxRate>> ListAsync(CancellationToken cancellationToken);

    Task<bool> IsInAnyProfileAsync(Guid rateId, CancellationToken cancellationToken);
}

public interface ITaxProfileRepository
{
    void Add(TaxProfile profile);

    void Remove(TaxProfile profile);

    Task<TaxProfile?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<TaxProfile>> ListAsync(CancellationToken cancellationToken);

    Task<TaxProfile?> GetDefaultAsync(CancellationToken cancellationToken);

    /// <summary>Clears the default flag of every profile but <paramref name="exceptId"/> (same transaction, before the new default is saved).</summary>
    Task ClearDefaultExceptAsync(Guid exceptId, CancellationToken cancellationToken);

    /// <summary>True when a category or product points at the profile.</summary>
    Task<bool> IsInUseAsync(Guid profileId, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(Guid profileId, CancellationToken cancellationToken);

    Task<bool> IsActiveAsync(Guid profileId, CancellationToken cancellationToken);
}

public interface ICategoryRepository
{
    void Add(Category category);

    Task<Category?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Category>> ListAsync(CancellationToken cancellationToken);

    Task<bool> HasChildrenAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> HasActiveProductsAsync(Guid id, CancellationToken cancellationToken);
}

public interface ISkuSequence
{
    /// <summary>Atomically reserves the next number of the prefix (the row lock is held until the transaction ends).</summary>
    Task<long> NextAsync(string prefix, CancellationToken cancellationToken);
}

public sealed record BarcodeOwner(string Code, Guid VariantId, string Sku);

public interface IProductRepository
{
    void Add(Product product, ProductVariant variant);

    void AddPriceHistory(PriceHistoryEntry entry);

    Task<Product?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<ProductVariant?> GetDefaultVariantAsync(Guid productId, CancellationToken cancellationToken);

    /// <summary>The variant and its product, tracked.</summary>
    Task<(ProductVariant Variant, Product Product)?> GetVariantAsync(Guid variantId, CancellationToken cancellationToken);

    Task<bool> SkuExistsAsync(string sku, Guid? exceptVariantId, CancellationToken cancellationToken);

    /// <summary>Owners of the given barcodes (any variant that is not soft-deleted).</summary>
    Task<IReadOnlyList<BarcodeOwner>> FindBarcodeOwnersAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken);

    Task<IReadOnlyList<(Product Product, ProductVariant Variant)>> GetByVariantIdsAsync(IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken);
}

/// <summary>Resolves the effective tax profile (CFG-05 RN-3/RN-4) for a product or variant; shared by the API and <c>ITaxResolver</c>.</summary>
public interface ITaxResolutionService
{
    /// <summary>Null when the product does not exist. The profile is null inside the result when nothing applies.</summary>
    Task<EffectiveTaxResult?> ResolveForProductAsync(Guid productId, DateTimeOffset instantUtc, CancellationToken cancellationToken);
}

public sealed record EffectiveTaxResult(DateOnly LocalDate, ResolvedTaxProfile? Profile);

/// <summary>Strategy: a named set of tax rates and profiles that can be imported with one call. Plugins register more templates.</summary>
public interface ITaxTemplateProvider
{
    /// <summary>Code used in <c>?template=</c> (e.g. <c>co-dian</c>).</summary>
    string Code { get; }

    TaxTemplate Build();
}

public sealed record TaxTemplateRate(string Name, TaxRateType Type, decimal Rate, bool IsCompound, string? FiscalCode);

public sealed record TaxTemplateProfile(string Name, IReadOnlyList<string> RateNames);

/// <summary>The default profile is applied only when the business has none yet.</summary>
public sealed record TaxTemplate(IReadOnlyList<TaxTemplateRate> Rates, IReadOnlyList<TaxTemplateProfile> Profiles, string? DefaultProfileName);

public interface IImportJobRepository
{
    void Add(ImportJob job);

    Task<ImportJob?> GetAsync(Guid id, CancellationToken cancellationToken);
}

/// <summary>Reads for the import planner (Dapper in Infrastructure).</summary>
public interface IProductImportLookups
{
    Task<IReadOnlyDictionary<string, ExistingVariant>> GetBySkusAsync(IReadOnlyCollection<string> skus, CancellationToken cancellationToken);

    Task<IReadOnlyList<BarcodeOwner>> GetBarcodeOwnersAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<string, Guid>> GetTaxProfileIdsByNameAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<CategoryRef>> GetCategoriesAsync(CancellationToken cancellationToken);
}

/// <summary>Current catalog state of a SKU, as the importer compares it with the file.</summary>
public sealed record ExistingVariant(
    Guid VariantId,
    Guid ProductId,
    string Sku,
    string Name,
    Guid? CategoryId,
    Guid? TaxProfileId,
    bool TrackStock,
    SellBy SellBy,
    string Uom,
    bool AllowZeroPrice,
    decimal Price,
    decimal Cost,
    decimal? LowStockThreshold,
    ItemStatus Status,
    IReadOnlyList<string> Barcodes);

/// <summary>Parsed CSV (BOM, delimiter and quoting already handled).</summary>
public sealed record CsvRow(int RowNumber, IReadOnlyDictionary<string, string> Values);

public sealed record CsvDocument(IReadOnlyList<string> Header, IReadOnlyList<CsvRow> Rows);

public sealed record CsvIssue(int Row, string Column, string Code, string Message, bool IsWarning);

public interface IProductCsvCodec
{
    /// <summary>Fails with INVALID_ENCODING (not UTF-8) or MISSING_HEADER (no <c>sku</c> column).</summary>
    OpenPos.SharedKernel.Results.Result<CsvDocument> Parse(Stream content, char delimiter, bool headerOnly = false);

    byte[] WriteIssues(IEnumerable<CsvIssue> issues);
}

/// <summary>Dapper read side for products, variants and price history.</summary>
public interface IProductQueries
{
    Task<OpenPos.Modules.Catalog.Application.Products.ProductDto?> GetAsync(Guid productId, CancellationToken cancellationToken);

    Task<OpenPos.Application.Abstractions.Pagination.CursorPage<OpenPos.Modules.Catalog.Application.Products.ProductDto>> ListAsync(
        OpenPos.Modules.Catalog.Application.Products.ProductListFilter filter,
        CancellationToken cancellationToken);

    Task<OpenPos.Modules.Catalog.Application.Products.VariantDto?> GetVariantAsync(Guid variantId, CancellationToken cancellationToken);

    Task<OpenPos.Application.Abstractions.Pagination.CursorPage<OpenPos.Modules.Catalog.Application.Products.PriceHistoryDto>> PriceHistoryAsync(
        Guid variantId,
        int limit,
        string? cursor,
        CancellationToken cancellationToken);
}

/// <summary>One catalog row in the CSV column layout (CAT-03). Streamed in SKU order.</summary>
public sealed record ProductExportRow(
    string Sku,
    string Name,
    string CategoryPath,
    string Barcode,
    decimal Price,
    decimal Cost,
    string TaxProfile,
    bool TrackStock,
    string SellBy,
    string Uom,
    decimal? LowStockThreshold,
    string Status);

public interface IProductExportReader
{
    IAsyncEnumerable<ProductExportRow> StreamAsync(ItemStatus? status, Guid? categoryId, CancellationToken cancellationToken);
}

/// <summary>
/// Runs the pending import jobs (validation of uploaded files and application of validated ones). The worker calls it on a schedule;
/// integration tests call it directly to run the jobs synchronously.
/// </summary>
public interface IImportJobProcessor
{
    /// <summary>Processes every pending job once and returns how many were handled.</summary>
    Task<int> ProcessPendingAsync(CancellationToken cancellationToken = default);
}
