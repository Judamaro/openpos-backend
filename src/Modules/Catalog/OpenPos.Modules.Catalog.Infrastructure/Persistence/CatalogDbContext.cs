// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence;

/// <summary>Counter of generated SKUs per category prefix.</summary>
internal sealed class SkuSequenceRow
{
    public string Prefix { get; set; } = string.Empty;

    public long LastValue { get; set; }
}

/// <summary>Projection of 30-day unit sales per variant; filled by the consumers of <c>sale.completed</c> / <c>sale.voided</c> (F6) and read by the POS search ordering.</summary>
internal sealed class VariantSalesStat
{
    public Guid VariantId { get; set; }

    public decimal Units30d { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>DbContext of the <c>catalog</c> schema: taxes, categories, products, variants, barcodes, price history and import jobs.</summary>
public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options, ModuleDbContextServices? services = null)
    : ModuleDbContext(options, services)
{
    /// <summary>The PostgreSQL schema of the module.</summary>
    public const string SchemaName = "catalog";

    /// <summary>Gets the tax rates.</summary>
    public DbSet<TaxRate> TaxRates => Set<TaxRate>();

    /// <summary>Gets the tax profiles.</summary>
    public DbSet<TaxProfile> TaxProfiles => Set<TaxProfile>();

    /// <summary>Gets the categories.</summary>
    public DbSet<Category> Categories => Set<Category>();

    /// <summary>Gets the products.</summary>
    public DbSet<Product> Products => Set<Product>();

    /// <summary>Gets the product variants.</summary>
    public DbSet<ProductVariant> Variants => Set<ProductVariant>();

    /// <summary>Gets the option axes of the products.</summary>
    public DbSet<ProductOption> ProductOptions => Set<ProductOption>();

    /// <summary>Gets the values of the option axes.</summary>
    public DbSet<ProductOptionValue> ProductOptionValues => Set<ProductOptionValue>();

    /// <summary>Gets the option values of the variants.</summary>
    public DbSet<VariantOptionValue> VariantOptionValues => Set<VariantOptionValue>();

    /// <summary>Gets the modifier groups.</summary>
    public DbSet<ModifierGroup> ModifierGroups => Set<ModifierGroup>();

    /// <summary>Gets the options of the modifier groups.</summary>
    public DbSet<ModifierOption> ModifierOptions => Set<ModifierOption>();

    /// <summary>Gets the assignment of modifier groups to products.</summary>
    public DbSet<ProductModifierGroup> ProductModifierGroups => Set<ProductModifierGroup>();

    /// <summary>Gets the price history entries.</summary>
    public DbSet<PriceHistoryEntry> PriceHistory => Set<PriceHistoryEntry>();

    /// <summary>Gets the CSV import jobs.</summary>
    public DbSet<ImportJob> ImportJobs => Set<ImportJob>();

    /// <summary>Gets the per-prefix SKU counters.</summary>
    internal DbSet<SkuSequenceRow> SkuSequences => Set<SkuSequenceRow>();

    /// <summary>Gets the sales statistics per variant.</summary>
    internal DbSet<VariantSalesStat> VariantSalesStats => Set<VariantSalesStat>();

    /// <summary>Gets the daily unit sales per variant.</summary>
    internal DbSet<VariantDailySale> VariantDailySales => Set<VariantDailySale>();

    /// <inheritdoc />
    protected override string Schema => SchemaName;

    /// <inheritdoc />
    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CatalogDbContext).Assembly);
}
