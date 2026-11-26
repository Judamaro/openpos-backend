// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Catalog.Domain;

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Configurations;

internal sealed class TaxRateConfiguration : IEntityTypeConfiguration<TaxRate>
{
    public void Configure(EntityTypeBuilder<TaxRate> b)
    {
        b.ToTable("tax_rates");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.DomainEvents);
        b.Ignore(x => x.Period);
        b.Ignore(x => x.Lineage);
        b.Property(x => x.Name).IsRequired().HasMaxLength(100);
        b.Property(x => x.Type).HasUpperSnakeConversion(20);
        b.Property(x => x.Rate).HasColumnType("numeric(9,6)");
        b.Property(x => x.FiscalCode).HasMaxLength(10);
        b.Property(x => x.ValidFrom).HasColumnType("date");
        b.Property(x => x.ValidTo).HasColumnType("date");
        b.Property(x => x.Status).HasUpperSnakeConversion(20);
        b.ToTable(t => t.HasCheckConstraint("ck_tax_rates_period", "valid_to IS NULL OR valid_from IS NULL OR valid_to >= valid_from"));
    }
}

internal sealed class TaxProfileConfiguration : IEntityTypeConfiguration<TaxProfile>
{
    public void Configure(EntityTypeBuilder<TaxProfile> b)
    {
        b.ToTable("tax_profiles");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.DomainEvents);
        b.Ignore(x => x.RateIds);
        b.Property(x => x.Name).IsRequired().HasMaxLength(100);
        b.Property(x => x.Status).HasUpperSnakeConversion(20);
        b.HasIndex(x => x.IsDefault).IsUnique().HasFilter("is_default");
        b.HasMany(x => x.Rates).WithOne().HasForeignKey(r => r.ProfileId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Rates).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class TaxProfileRateConfiguration : IEntityTypeConfiguration<TaxProfileRate>
{
    public void Configure(EntityTypeBuilder<TaxProfileRate> b)
    {
        b.ToTable("tax_profile_rates");
        b.HasKey(x => new { x.ProfileId, x.RateId });
        b.HasOne<TaxRate>().WithMany().HasForeignKey(x => x.RateId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> b)
    {
        b.ToTable("categories");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.DomainEvents);
        b.Property(x => x.Name).IsRequired().HasMaxLength(100);
        b.Property(x => x.CodePrefix).IsRequired().HasMaxLength(8);
        b.Property(x => x.Color).HasMaxLength(20);
        b.Property(x => x.Status).HasUpperSnakeConversion(20);
        b.HasIndex(x => x.ParentId);
        b.HasOne<Category>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TaxProfile>().WithMany().HasForeignKey(x => x.TaxProfileId).OnDelete(DeleteBehavior.Restrict);
        b.HasQueryFilter(x => x.DeletedAt == null);
    }
}

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> b)
    {
        b.ToTable("products");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.DomainEvents);
        b.Property(x => x.Name).IsRequired().HasMaxLength(200);
        b.Property(x => x.Description).HasMaxLength(2000);
        b.Property(x => x.Brand).HasMaxLength(100);
        b.Property(x => x.SellBy).HasUpperSnakeConversion(10);
        b.Property(x => x.Uom).IsRequired().HasMaxLength(10);
        b.Property(x => x.Status).HasUpperSnakeConversion(20);
        b.HasIndex(x => x.CategoryId);
        b.HasIndex(x => x.TaxProfileId);
        b.HasIndex(x => x.UpdatedAt);
        b.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TaxProfile>().WithMany().HasForeignKey(x => x.TaxProfileId).OnDelete(DeleteBehavior.Restrict);
        b.HasQueryFilter(x => x.DeletedAt == null);
    }
}

internal sealed class ProductVariantConfiguration : IEntityTypeConfiguration<ProductVariant>
{
    public void Configure(EntityTypeBuilder<ProductVariant> b)
    {
        b.ToTable("product_variants");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.DomainEvents);
        b.Property(x => x.Sku).IsRequired().HasMaxLength(64);
        b.Property(x => x.NameSuffix).HasMaxLength(100);
        b.Property(x => x.Price).HasColumnType("numeric(19,4)");
        b.Property(x => x.Cost).HasColumnType("numeric(19,4)");
        b.Property(x => x.LowStockThreshold).HasColumnType("numeric(19,3)");
        b.Property(x => x.Status).HasUpperSnakeConversion(20);
        b.HasIndex(x => x.ProductId);
        b.HasIndex(x => x.UpdatedAt);
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Barcodes).WithOne().HasForeignKey(x => x.VariantId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Barcodes).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasQueryFilter(x => x.DeletedAt == null);
        b.ToTable(t => t.HasCheckConstraint("ck_product_variants_price", "price >= 0 AND cost >= 0"));

        // Unique lower(sku) among non-deleted variants is an expression index: created with raw SQL in the migration (ix_product_variants_sku_lower).
    }
}

internal sealed class VariantBarcodeConfiguration : IEntityTypeConfiguration<VariantBarcode>
{
    public void Configure(EntityTypeBuilder<VariantBarcode> b)
    {
        b.ToTable("variant_barcodes");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever(); // client-generated ids: a barcode added to a tracked variant must be inserted, not updated
        b.Property(x => x.Code).IsRequired().HasMaxLength(80);
        b.Property(x => x.Symbology).HasConversion(v => BarcodeSymbologies.ToWire(v), s => ParseSymbology(s)).HasMaxLength(10);
        b.HasIndex(x => x.Code).IsUnique();
        b.HasIndex(x => x.VariantId);
    }

    private static OpenPos.SharedKernel.ValueObjects.BarcodeSymbology ParseSymbology(string wire) =>
        BarcodeSymbologies.TryParse(wire, out var parsed) ? parsed : OpenPos.SharedKernel.ValueObjects.BarcodeSymbology.Internal;
}

internal sealed class PriceHistoryConfiguration : IEntityTypeConfiguration<PriceHistoryEntry>
{
    public void Configure(EntityTypeBuilder<PriceHistoryEntry> b)
    {
        b.ToTable("price_history");
        b.HasKey(x => x.Id);
        b.Property(x => x.OldPrice).HasColumnType("numeric(19,4)");
        b.Property(x => x.NewPrice).HasColumnType("numeric(19,4)");
        b.Property(x => x.OldCost).HasColumnType("numeric(19,4)");
        b.Property(x => x.NewCost).HasColumnType("numeric(19,4)");
        b.Property(x => x.Reason).HasMaxLength(200);
        b.HasIndex(x => new { x.VariantId, x.ChangedAt });
        b.HasOne<ProductVariant>().WithMany().HasForeignKey(x => x.VariantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ImportJobConfiguration : IEntityTypeConfiguration<ImportJob>
{
    public void Configure(EntityTypeBuilder<ImportJob> b)
    {
        b.ToTable("import_jobs");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.DomainEvents);
        b.Property(x => x.Type).IsRequired().HasMaxLength(20);
        b.Property(x => x.Mode).HasUpperSnakeConversion(20);
        b.Property(x => x.Status).HasUpperSnakeConversion(20);
        b.Property(x => x.FailureReason).HasMaxLength(500);
        b.Property<DateTimeOffset?>("ClaimedAt");
        b.OwnsOne(x => x.Options, o => o.ToJson("options"));
        b.HasIndex(x => x.Status);
    }
}

internal sealed class SkuSequenceConfiguration : IEntityTypeConfiguration<SkuSequenceRow>
{
    public void Configure(EntityTypeBuilder<SkuSequenceRow> b)
    {
        b.ToTable("sku_sequences");
        b.HasKey(x => x.Prefix);
        b.Property(x => x.Prefix).HasMaxLength(16);
    }
}

internal sealed class VariantSalesStatConfiguration : IEntityTypeConfiguration<VariantSalesStat>
{
    public void Configure(EntityTypeBuilder<VariantSalesStat> b)
    {
        b.ToTable("variant_sales_stats");
        b.HasKey(x => x.VariantId);
        b.Property(x => x.Units30d).HasColumnName("units_30d").HasColumnType("numeric(19,3)");
    }
}
