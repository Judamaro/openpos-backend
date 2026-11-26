// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Catalog.Domain;

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence;

/// <summary>Counter of generated SKUs per category prefix.</summary>
internal sealed class SkuSequenceRow
{
    public string Prefix { get; set; } = string.Empty;

    public long LastValue { get; set; }
}

/// <summary>Projection of 30-day unit sales per variant; filled by a consumer of <c>sale.completed</c> in a later phase and read by the POS search ordering.</summary>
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
    public const string SchemaName = "catalog";

    public DbSet<TaxRate> TaxRates => Set<TaxRate>();

    public DbSet<TaxProfile> TaxProfiles => Set<TaxProfile>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<ProductVariant> Variants => Set<ProductVariant>();

    public DbSet<PriceHistoryEntry> PriceHistory => Set<PriceHistoryEntry>();

    public DbSet<ImportJob> ImportJobs => Set<ImportJob>();

    internal DbSet<SkuSequenceRow> SkuSequences => Set<SkuSequenceRow>();

    internal DbSet<VariantSalesStat> VariantSalesStats => Set<VariantSalesStat>();

    protected override string Schema => SchemaName;

    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CatalogDbContext).Assembly);
}
