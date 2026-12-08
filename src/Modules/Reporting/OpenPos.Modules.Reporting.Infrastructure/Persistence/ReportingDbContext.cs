// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Infrastructure.Persistence;

/// <summary>DbContext of the <c>reporting</c> schema: the daily facts and the export jobs.</summary>
/// <param name="options">The options.</param>
/// <param name="services">The module services; <c>null</c> at design time.</param>
public sealed class ReportingDbContext(DbContextOptions<ReportingDbContext> options, ModuleDbContextServices? services = null)
    : ModuleDbContext(options, services)
{
    /// <summary>The schema name.</summary>
    public const string SchemaName = "reporting";

    /// <summary>Gets the daily sales facts.</summary>
    public DbSet<SalesDailyFact> SalesDailyFacts => Set<SalesDailyFact>();

    /// <summary>Gets the void rows of the sales facts.</summary>
    public DbSet<SalesVoidFact> SalesVoidFacts => Set<SalesVoidFact>();

    /// <summary>Gets the daily payments facts.</summary>
    public DbSet<PaymentDailyFact> PaymentDailyFacts => Set<PaymentDailyFact>();

    /// <summary>Gets the void rows of the payments facts.</summary>
    public DbSet<PaymentVoidFact> PaymentVoidFacts => Set<PaymentVoidFact>();

    /// <summary>Gets the records of the sales (and voids) already projected into the facts.</summary>
    public DbSet<FactProjection> FactProjections => Set<FactProjection>();

    /// <summary>Gets the export jobs.</summary>
    public DbSet<ExportJob> ExportJobs => Set<ExportJob>();

    /// <inheritdoc />
    protected override string Schema => SchemaName;

    /// <inheritdoc />
    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ReportingDbContext).Assembly);
}
