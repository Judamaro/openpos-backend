// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence;

/// <summary>A row of the <c>discount_reasons</c> catalog (POS-03 RN-5).</summary>
internal sealed class DiscountReasonRow : AuditedRow
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Status { get; set; } = "ACTIVE";

    public int SortOrder { get; set; }
}

/// <summary>DbContext of the <c>sales</c> schema: sales, their lines, taxes and payments, printers and templates, and the discount and void reasons.</summary>
/// <param name="options">The options.</param>
/// <param name="services">The services.</param>
internal sealed class SalesDbContext(DbContextOptions<SalesDbContext> options, ModuleDbContextServices? services = null)
    : ModuleDbContext(options, services)
{
    /// <summary>The schema name.</summary>
    public const string SchemaName = "sales";

    /// <summary>Gets the sales.</summary>
    public DbSet<Sale> Sales => Set<Sale>();

    /// <summary>Gets the sale lines.</summary>
    public DbSet<SaleLine> SaleLines => Set<SaleLine>();

    /// <summary>Gets the sale line taxes.</summary>
    public DbSet<SaleLineTax> SaleLineTaxes => Set<SaleLineTax>();

    /// <summary>Gets the payments.</summary>
    public DbSet<Payment> Payments => Set<Payment>();

    /// <summary>Gets the printers.</summary>
    public DbSet<Printer> Printers => Set<Printer>();

    /// <summary>Gets the print templates.</summary>
    public DbSet<PrintTemplate> PrintTemplates => Set<PrintTemplate>();

    /// <summary>Gets the single-row sales settings.</summary>
    public DbSet<SalesSettings> SalesSettings => Set<SalesSettings>();

    /// <summary>Gets the coupons.</summary>
    public DbSet<Coupon> Coupons => Set<Coupon>();

    /// <summary>Gets the uses of the coupons.</summary>
    public DbSet<CouponRedemption> CouponRedemptions => Set<CouponRedemption>();

    internal DbSet<DiscountReasonRow> DiscountReasons => Set<DiscountReasonRow>();

    internal DbSet<VoidReasonRow> VoidReasons => Set<VoidReasonRow>();

    /// <summary>Gets the schema.</summary>
    protected override string Schema => SchemaName;

    /// <summary>Configure module.</summary>
    /// <param name="modelBuilder">The model builder.</param>
    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SalesDbContext).Assembly);
}
