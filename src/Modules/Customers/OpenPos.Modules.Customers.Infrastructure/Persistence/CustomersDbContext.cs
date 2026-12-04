// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Persistence;

/// <summary>DbContext of the <c>customers</c> schema.</summary>
/// <param name="options">The options.</param>
/// <param name="services">The module services (audit, clock, current user); <c>null</c> at design time.</param>
internal sealed class CustomersDbContext(DbContextOptions<CustomersDbContext> options, ModuleDbContextServices? services = null)
    : ModuleDbContext(options, services)
{
    /// <summary>The schema name.</summary>
    public const string SchemaName = "customers";

    /// <summary>Gets the customers.</summary>
    public DbSet<Customer> Customers => Set<Customer>();

    /// <summary>Gets the credit ledger lines.</summary>
    public DbSet<CustomerCreditEntry> CreditEntries => Set<CustomerCreditEntry>();

    /// <summary>Gets the loyalty ledger lines.</summary>
    public DbSet<CustomerLoyaltyEntry> LoyaltyEntries => Set<CustomerLoyaltyEntry>();

    /// <summary>Gets the single-row loyalty settings.</summary>
    public DbSet<LoyaltySettings> LoyaltySettings => Set<LoyaltySettings>();

    /// <summary>Gets the purchase metrics per customer.</summary>
    public DbSet<CustomerStats> CustomerStats => Set<CustomerStats>();

    /// <summary>Gets the units bought per customer and variant.</summary>
    public DbSet<CustomerProductStat> CustomerProductStats => Set<CustomerProductStat>();

    /// <summary>Gets the schema.</summary>
    protected override string Schema => SchemaName;

    /// <summary>Applies the entity configurations of the assembly.</summary>
    /// <param name="modelBuilder">The model builder.</param>
    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CustomersDbContext).Assembly);
}
